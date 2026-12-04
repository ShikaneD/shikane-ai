using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using ShikaneAI.Api.Domain;

namespace ShikaneAI.Api.Endpoints;

public static class AuthEndpoints
{
    public static WebApplication MapAuthEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/auth")
            .WithTags("Authentication")
            .RequireRateLimiting("identity");

        group.MapIdentityApi<ApplicationUser>();
        group.MapPost("/logout", async (SignInManager<ApplicationUser> signInManager) =>
        {
            await signInManager.SignOutAsync();
            return Results.NoContent();
        }).RequireAuthorization()
          .WithSummary("Sign out of the application");

        group.MapGet("/me", (ClaimsPrincipal principal) =>
        {
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            var email = principal.FindFirstValue(ClaimTypes.Email);
            return userId is null
                ? Results.Unauthorized()
                : Results.Ok(new AuthenticatedUserResponse(userId, email));
        }).RequireAuthorization()
          .WithSummary("Get the signed-in user")
          .Produces<AuthenticatedUserResponse>();

        return app;
    }

    /// <summary>Returns the account currently authenticated by the application.</summary>
    public sealed record AuthenticatedUserResponse(string Id, string? Email);
}
