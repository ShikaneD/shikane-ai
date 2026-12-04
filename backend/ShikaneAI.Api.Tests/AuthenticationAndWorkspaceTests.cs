using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ShikaneAI.Api.Data;
using ShikaneAI.Api.Domain;
using ShikaneAI.Api.Endpoints;
using ShikaneAI.Api.Services;
using Xunit;

namespace ShikaneAI.Api.Tests;

public sealed class AuthenticationAndWorkspaceTests : IAsyncLifetime
{
    private readonly string _databaseName = $"auth-tests-{Guid.NewGuid():N}";
    private WebApplication _app = null!;

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.WebHost.UseTestServer();
        builder.Services.AddDbContext<ShikaneDbContext>(options =>
            options.UseInMemoryDatabase(_databaseName));
        builder.Services.AddShikaneAuthentication(builder.Configuration);
        _app = builder.Build();
        _app.UseRouting();
        _app.UseRateLimiter();
        _app.UseAuthentication();
        _app.UseAuthorization();
        _app.MapAuthEndpoints();
        _app.MapGroup("/api").RequireAuthorization()
            .MapGet("/workspace", (ClaimsPrincipal principal) =>
                Results.Ok(new { userId = principal.FindFirstValue(ClaimTypes.NameIdentifier) }));
        await _app.StartAsync();
    }

    [Fact]
    public async Task LocalAccountCanRegisterSignInPersistAcrossRequestsAndSignOut()
    {
        using var client = _app.GetTestClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/workspace")).StatusCode);

        var registration = await client.PostAsJsonAsync("/api/auth/register", new
        {
            email = "workspace-user@example.test",
            password = "StrongPassword!123"
        });
        Assert.True(registration.IsSuccessStatusCode, await registration.Content.ReadAsStringAsync());
        await using (var scope = _app.Services.CreateAsyncScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await userManager.FindByEmailAsync("workspace-user@example.test");
            Assert.NotNull(user?.PasswordHash);
            Assert.NotEqual("StrongPassword!123", user.PasswordHash);
        }

        var signIn = await client.PostAsJsonAsync("/api/auth/login?useCookies=true", new
        {
            email = "workspace-user@example.test",
            password = "StrongPassword!123"
        });
        Assert.True(signIn.IsSuccessStatusCode, await signIn.Content.ReadAsStringAsync());

        var cookie = Assert.Single(signIn.Headers.GetValues("Set-Cookie"),
            value => value.StartsWith("ShikaneAI.Auth=", StringComparison.Ordinal));
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=lax", cookie, StringComparison.OrdinalIgnoreCase);
        client.DefaultRequestHeaders.Add("Cookie", cookie.Split(';', 2)[0]);

        var currentUser = await client.GetFromJsonAsync<AuthEndpoints.AuthenticatedUserResponse>("/api/auth/me");
        var workspace = await client.GetFromJsonAsync<WorkspaceResponse>("/api/workspace");
        Assert.NotNull(currentUser);
        Assert.Equal(currentUser.Id, workspace?.UserId);

        var signOut = await client.PostAsync("/api/auth/logout", content: null);
        Assert.True(signOut.IsSuccessStatusCode,
            $"Logout returned {(int)signOut.StatusCode}: {await signOut.Content.ReadAsStringAsync()}");
        Assert.Contains(signOut.Headers.GetValues("Set-Cookie"),
            value => value.StartsWith("ShikaneAI.Auth=", StringComparison.Ordinal) &&
                     value.Contains("expires=Thu, 01 Jan 1970", StringComparison.OrdinalIgnoreCase));

        client.DefaultRequestHeaders.Remove("Cookie");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/workspace")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
    }

    public async Task DisposeAsync() => await _app.DisposeAsync();

    private sealed record WorkspaceResponse(string UserId);
}
