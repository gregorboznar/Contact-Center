using System.Security.Claims;
using ContactCenter.Contracts.AdminUsers;
using ContactCenter.Data;
using ContactCenter.Extensions;
using ContactCenter.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ContactCenter.Controllers;

[ApiController]
[Route("api/admin/users")]
[Authorize(Roles = AdminRoleName)]
public class AdminUsersController(
    AppDbContext dbContext,
    UserManager<User> userManager
) : ControllerBase
{
    private const string AdminRoleName = "Admin";

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<AdminUserDto>>> GetUsers()
    {
        var userQuery = dbContext.Users
            .AsNoTracking()
            .OrderBy(user => user.CreatedAt);

        var users = await ProjectUsers(userQuery).ToListAsync();

        return Ok(users);
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<AdminUserDto>> GetUser(Guid id)
    {
        var user = await ProjectUsers().SingleOrDefaultAsync(user => user.Id == id);

        if (user is null)
        {
            return NotFoundProblem("User was not found.");
        }

        return Ok(user);
    }

    [HttpPost]
    public async Task<ActionResult<AdminUserDto>> CreateUser(CreateAdminUserRequestDto request)
    {
        var user = new User
        {
            UserName = request.Email.Trim(),
            Email = request.Email.Trim(),
            EmailConfirmed = true,
            FirstName = request.FirstName.Trim(),
            LastName = request.LastName?.Trim(),
            IsActive = true
        };

        var createResult = await userManager.CreateAsync(user, request.Password);

        if (!createResult.Succeeded)
        {
            return this.ToValidationProblem(createResult.Errors);
        }

        if (request.IsAdmin)
        {
            var roleResult = await userManager.AddToRoleAsync(user, AdminRoleName);

            if (!roleResult.Succeeded)
            {
                await userManager.DeleteAsync(user);
                return this.ToValidationProblem(roleResult.Errors);
            }
        }

        var createdUser = await ProjectUsers().SingleAsync(entry => entry.Id == user.Id);
        return CreatedAtAction(nameof(GetUser), new { id = user.Id }, createdUser);
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<AdminUserDto>> UpdateUser(Guid id, UpdateAdminUserRequestDto request)
    {
        var user = await userManager.FindByIdAsync(id.ToString());

        if (user is null)
        {
            return NotFoundProblem("User was not found.");
        }

        var isCurrentlyAdmin = await userManager.IsInRoleAsync(user, AdminRoleName);

        if (BlocksLastActiveAdmin(isCurrentlyAdmin, user.IsActive, request.IsAdmin, request.IsActive) &&
            await CountActiveAdminsAsync() <= 1)
        {
            return LastActiveAdminProblem();
        }

        user.Email = request.Email.Trim();
        user.UserName = request.Email.Trim();
        user.FirstName = request.FirstName.Trim();
        user.LastName = request.LastName?.Trim();
        user.IsActive = request.IsActive;

        var updateResult = await userManager.UpdateAsync(user);

        if (!updateResult.Succeeded)
        {
            return this.ToValidationProblem(updateResult.Errors);
        }

        var roleResult = await UpdateAdminRoleAsync(user, isCurrentlyAdmin, request.IsAdmin);

        if (roleResult is not null)
        {
            return roleResult;
        }

        var updatedUser = await ProjectUsers().SingleAsync(entry => entry.Id == user.Id);
        return Ok(updatedUser);
    }

    [HttpPost("{id:guid}/deactivate")]
    public async Task<ActionResult<AdminUserDto>> DeactivateUser(Guid id)
    {
        var user = await userManager.FindByIdAsync(id.ToString());

        if (user is null)
        {
            return NotFoundProblem("User was not found.");
        }

        var isAdmin = await userManager.IsInRoleAsync(user, AdminRoleName);

        if (BlocksLastActiveAdmin(isAdmin, user.IsActive, isAdmin, willRemainActive: false) &&
            await CountActiveAdminsAsync() <= 1)
        {
            return LastActiveAdminProblem();
        }

        if (!user.IsActive)
        {
            var existingUser = await ProjectUsers().SingleAsync(entry => entry.Id == user.Id);
            return Ok(existingUser);
        }

        user.IsActive = false;
        var result = await userManager.UpdateAsync(user);

        if (!result.Succeeded)
        {
            return this.ToValidationProblem(result.Errors);
        }

        var updatedUser = await ProjectUsers().SingleAsync(entry => entry.Id == user.Id);
        return Ok(updatedUser);
    }

    [HttpPost("{id:guid}/activate")]
    public async Task<ActionResult<AdminUserDto>> ActivateUser(Guid id)
    {
        var user = await userManager.FindByIdAsync(id.ToString());

        if (user is null)
        {
            return NotFoundProblem("User was not found.");
        }

        if (user.IsActive)
        {
            var existingUser = await ProjectUsers().SingleAsync(entry => entry.Id == user.Id);
            return Ok(existingUser);
        }

        user.IsActive = true;
        var result = await userManager.UpdateAsync(user);

        if (!result.Succeeded)
        {
            return this.ToValidationProblem(result.Errors);
        }

        var updatedUser = await ProjectUsers().SingleAsync(entry => entry.Id == user.Id);
        return Ok(updatedUser);
    }

    private IQueryable<AdminUserDto> ProjectUsers(IQueryable<User> users) =>
        from user in users
        join userRole in dbContext.UserRoles.AsNoTracking() on user.Id equals userRole.UserId into userRoles
        select new AdminUserDto(
            user.Id,
            user.Email ?? string.Empty,
            user.FirstName,
            user.LastName,
            user.IsActive,
            user.CreatedAt,
            userRoles.Any(role => dbContext.Roles.Any(dbRole => dbRole.Id == role.RoleId && dbRole.Name == AdminRoleName))
        );
    private IQueryable<AdminUserDto> ProjectUsers() =>
    ProjectUsers(dbContext.Users.AsNoTracking());

    private async Task<ActionResult?> UpdateAdminRoleAsync(User user, bool isCurrentlyAdmin, bool shouldBeAdmin)
    {
        if (isCurrentlyAdmin == shouldBeAdmin)
        {
            return null;
        }

        IdentityResult roleResult = shouldBeAdmin
            ? await userManager.AddToRoleAsync(user, AdminRoleName)
            : await userManager.RemoveFromRoleAsync(user, AdminRoleName);

        if (!roleResult.Succeeded)
        {
            return this.ToValidationProblem(roleResult.Errors);
        }

        return null;
    }

    private async Task<int> CountActiveAdminsAsync() =>
        await (
            from user in dbContext.Users.AsNoTracking()
            join userRole in dbContext.UserRoles.AsNoTracking() on user.Id equals userRole.UserId
            join role in dbContext.Roles.AsNoTracking() on userRole.RoleId equals role.Id
            where role.Name == AdminRoleName && user.IsActive
            select user.Id
        ).Distinct().CountAsync();

    private static bool BlocksLastActiveAdmin(bool isCurrentlyAdmin, bool isCurrentlyActive, bool willRemainAdmin, bool willRemainActive) =>
        isCurrentlyAdmin && isCurrentlyActive && (!willRemainAdmin || !willRemainActive);

    private ActionResult<AdminUserDto> NotFoundProblem(string detail) =>
        NotFound(new ProblemDetails
        {
            Title = "Resource not found",
            Detail = detail,
            Status = StatusCodes.Status404NotFound
        });

    private ActionResult<AdminUserDto> LastActiveAdminProblem()
    {
        ModelState.AddModelError("isAdmin", "The last active admin account cannot be deactivated or demoted.");
        return ValidationProblem(ModelState);
    }
}
