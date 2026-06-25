using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using Microsoft.AspNetCore.Identity;

namespace ContactCenter.Extensions;

public static class IdentityErrorExtensions
{
    public static ActionResult ToValidationProblem(this ControllerBase controller, IEnumerable<IdentityError> errors)
    {
        var modelState = new ModelStateDictionary();

        foreach (var error in errors)
        {
            var key = MapKey(error.Code);
            modelState.AddModelError(key, error.Description);
        }

        return controller.ValidationProblem(modelState);
    }

    private static string MapKey(string code) =>
        code switch
        {
            nameof(IdentityErrorDescriber.DuplicateEmail) => "email",
            nameof(IdentityErrorDescriber.DuplicateUserName) => "email",
            nameof(IdentityErrorDescriber.InvalidEmail) => "email",
            nameof(IdentityErrorDescriber.InvalidUserName) => "email",
            nameof(IdentityErrorDescriber.PasswordTooShort) => "password",
            nameof(IdentityErrorDescriber.PasswordRequiresDigit) => "password",
            nameof(IdentityErrorDescriber.PasswordRequiresLower) => "password",
            nameof(IdentityErrorDescriber.PasswordRequiresUpper) => "password",
            nameof(IdentityErrorDescriber.PasswordRequiresNonAlphanumeric) => "password",
            _ => string.Empty
        };
}
