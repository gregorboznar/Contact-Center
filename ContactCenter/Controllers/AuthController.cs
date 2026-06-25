using System.Security.Claims;
using ContactCenter.Contracts.Auth;
using ContactCenter.Data;
using ContactCenter.Extensions;
using ContactCenter.Models;
using ContactCenter.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ContactCenter.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController(
    UserManager<User> userManager,
    SignInManager<User> signInManager,
    AppDbContext dbContext,
    IJwtTokenService jwtTokenService,
    IWebHostEnvironment environment
) : ControllerBase
{
    private const string RefreshTokenCookieName = "refreshToken";

    [HttpPost("login")]
    public async Task<ActionResult<AuthResponseDto>> Login(LoginRequestDto request)
    {
        var user = await userManager.FindByEmailAsync(request.Email);

        if (user is null || !user.IsActive)
        {
            return UnauthorizedProblem("Invalid email or password.");
        }

        var result = await signInManager.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: false);

        if (!result.Succeeded)
        {
            return UnauthorizedProblem("Invalid email or password.");
        }

        var response = await IssueAuthResponseAsync(user);
        return Ok(response);
    }

    [HttpPost("refresh")]
    public async Task<ActionResult<AuthResponseDto>> Refresh()
    {
        var refreshToken = Request.Cookies[RefreshTokenCookieName];

        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            ClearRefreshTokenCookie();
            return UnauthorizedProblem("Refresh token is missing.");
        }

        var tokenHash = jwtTokenService.HashRefreshToken(refreshToken);
        var storedToken = await dbContext.RefreshTokens
            .Include(token => token.User)
            .SingleOrDefaultAsync(token => token.TokenHash == tokenHash);

        if (storedToken is null)
        {
            ClearRefreshTokenCookie();
            return UnauthorizedProblem("Refresh token is invalid.");
        }

        if (storedToken.RevokedAt is not null)
        {
            await RevokeAllActiveRefreshTokensAsync(storedToken.UserId);
            ClearRefreshTokenCookie();
            return UnauthorizedProblem("Refresh token is no longer valid.");
        }

        if (storedToken.ExpiresAt <= DateTime.UtcNow || !storedToken.User.IsActive)
        {
            storedToken.RevokedAt ??= DateTime.UtcNow;
            await dbContext.SaveChangesAsync();
            ClearRefreshTokenCookie();
            return UnauthorizedProblem("Refresh token has expired.");
        }

        var response = await RotateRefreshTokenAsync(storedToken);
        return Ok(response);
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        var refreshToken = Request.Cookies[RefreshTokenCookieName];

        if (!string.IsNullOrWhiteSpace(refreshToken))
        {
            var tokenHash = jwtTokenService.HashRefreshToken(refreshToken);
            var storedToken = await dbContext.RefreshTokens.SingleOrDefaultAsync(token => token.TokenHash == tokenHash);

            if (storedToken is not null && storedToken.RevokedAt is null)
            {
                storedToken.RevokedAt = DateTime.UtcNow;
                await dbContext.SaveChangesAsync();
            }
        }

        ClearRefreshTokenCookie();
        return NoContent();
    }

    [Authorize]
    [HttpGet("me")]
    public async Task<ActionResult<AuthenticatedUserDto>> Me()
    {
        var user = await GetCurrentUserAsync();

        if (user is null || !user.IsActive)
        {
            return UnauthorizedProblem("Authentication is required.");
        }

        var roles = await userManager.GetRolesAsync(user);
        return Ok(MapAuthenticatedUser(user, roles));
    }

    private async Task<AuthResponseDto> IssueAuthResponseAsync(User user)
    {
        var refreshIssue = jwtTokenService.CreateRefreshToken(user.Id);
        var refreshToken = new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            TokenHash = refreshIssue.TokenHash,
            ExpiresAt = refreshIssue.ExpiresAt,
            CreatedAt = DateTime.UtcNow
        };

        dbContext.RefreshTokens.Add(refreshToken);
        await dbContext.SaveChangesAsync();

        WriteRefreshTokenCookie(refreshIssue.Token, refreshIssue.ExpiresAt);

        var roles = await userManager.GetRolesAsync(user);
        var accessToken = jwtTokenService.CreateAccessToken(user, roles);

        return new AuthResponseDto(accessToken.Token, MapAuthenticatedUser(user, roles));
    }

    private async Task<AuthResponseDto> RotateRefreshTokenAsync(RefreshToken currentToken)
    {
        var replacementIssue = jwtTokenService.CreateRefreshToken(currentToken.UserId);
        currentToken.RevokedAt = DateTime.UtcNow;
        currentToken.ReplacedByTokenHash = replacementIssue.TokenHash;

        dbContext.RefreshTokens.Add(new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = currentToken.UserId,
            TokenHash = replacementIssue.TokenHash,
            ExpiresAt = replacementIssue.ExpiresAt,
            CreatedAt = DateTime.UtcNow
        });

        await dbContext.SaveChangesAsync();
        WriteRefreshTokenCookie(replacementIssue.Token, replacementIssue.ExpiresAt);

        var roles = await userManager.GetRolesAsync(currentToken.User);
        var accessToken = jwtTokenService.CreateAccessToken(currentToken.User, roles);

        return new AuthResponseDto(accessToken.Token, MapAuthenticatedUser(currentToken.User, roles));
    }

    private async Task RevokeAllActiveRefreshTokensAsync(Guid userId)
    {
        var activeTokens = await dbContext.RefreshTokens
            .Where(token => token.UserId == userId && token.RevokedAt == null && token.ExpiresAt > DateTime.UtcNow)
            .ToListAsync();

        if (activeTokens.Count == 0)
        {
            return;
        }

        var revokedAt = DateTime.UtcNow;

        foreach (var token in activeTokens)
        {
            token.RevokedAt = revokedAt;
        }

        await dbContext.SaveChangesAsync();
    }

    private void WriteRefreshTokenCookie(string token, DateTime expiresAt)
    {
        Response.Cookies.Append(
            RefreshTokenCookieName,
            token,
            new CookieOptions
            {
                HttpOnly = true,
                SameSite = SameSiteMode.Lax,
                Secure = !environment.IsDevelopment(),
                Expires = expiresAt,
                Path = "/api/auth",
                IsEssential = true
            }
        );
    }

    private void ClearRefreshTokenCookie()
    {
        Response.Cookies.Delete(
            RefreshTokenCookieName,
            new CookieOptions
            {
                HttpOnly = true,
                SameSite = SameSiteMode.Lax,
                Secure = !environment.IsDevelopment(),
                Path = "/api/auth",
                IsEssential = true
            }
        );
    }

    private async Task<User?> GetCurrentUserAsync()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (userId is null)
        {
            return null;
        }

        return await userManager.FindByIdAsync(userId);
    }

    private AuthenticatedUserDto MapAuthenticatedUser(User user, IEnumerable<string> roles) =>
        new(
            user.Id,
            user.Email ?? string.Empty,
            user.FirstName,
            user.LastName,
            user.IsActive,
            roles.ToArray()
        );

    private ActionResult UnauthorizedProblem(string detail) =>
        Unauthorized(new ProblemDetails
        {
            Title = "Authentication failed",
            Detail = detail,
            Status = StatusCodes.Status401Unauthorized
        });
}
