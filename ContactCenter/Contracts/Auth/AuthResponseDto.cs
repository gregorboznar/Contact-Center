namespace ContactCenter.Contracts.Auth;

public sealed record AuthResponseDto(string AccessToken, AuthenticatedUserDto User);
