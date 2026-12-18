extern alias identity;

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using identity::soft.square.net.WebApi.Identity.Server.Account;
using identity::soft.square.net.WebApi.Identity.Server.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SkiaSharp;

namespace soft.square.net.WebApi.Tests.Security;

/// <summary>Profile pictures: <c>/api/account/me/avatar</c> and the tenant's <c>avatars/{userId}</c>.</summary>
public sealed class AvatarTests : IdentityHostTest
{
    private const string Own = "api/account/me/avatar";

    protected override void ConfigureHost(WebApplicationBuilder builder) =>
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Identity:BlazorClient:RedirectUris:0"] = "http://localhost:5070/authentication/login-callback",
        });

    private async Task<string> AddAsync(string name, MembershipStatus status)
    {
        await using var scope = _app.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDb>();
        var user = new ApplicationUser { UserName = $"{name}@test", Email = $"{name}@test", DisplayName = name, EmailConfirmed = true };
        (await users.CreateAsync(user, Password)).Succeeded.ShouldBeTrue();
        db.TenantMemberships.Add(new TenantMembership
        {
            UserId = user.Id, TenantId = "acme", Status = status, Role = MembershipRoles.Member,
            JoinedAt = status == MembershipStatus.Invited ? null : DateTimeOffset.UtcNow,
        });
        await db.SaveChangesAsync(Ct);
        return user.Id;
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string token, string url, HttpContent? content = null)
    {
        using var request = new HttpRequestMessage(method, url) { Content = content };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await _http.SendAsync(request, Ct);
    }

    private static ByteArrayContent Png(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(SKColors.Teal);
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        var content = new ByteArrayContent(data.ToArray());
        content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        return content;
    }

    private async Task<string?> UploadAsync(string token)
    {
        using var response = await SendAsync(HttpMethod.Put, token, Own, Png(600, 400));
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("avatarVersion").GetString();
    }

    [Fact]
    public async Task An_upload_is_kept_as_a_small_square_and_colleagues_see_it()
    {
        var mona = await AddAsync("mona", MembershipStatus.Active);
        await AddAsync("sami", MembershipStatus.Active);
        var token = await OwnTokenAsync("mona", "acme");
        var version = await UploadAsync(token);
        version.ShouldNotBeNullOrEmpty();

        var colleague = await OwnTokenAsync("sami", "acme");
        using var picture = await SendAsync(HttpMethod.Get, colleague, $"api/tenants/acme/avatars/{mona}?v={version}");

        picture.StatusCode.ShouldBe(HttpStatusCode.OK);
        picture.Content.Headers.ContentType!.MediaType.ShouldBe("image/webp");
        picture.Headers.CacheControl!.Private.ShouldBeTrue();
        using var decoded = SKBitmap.Decode(await picture.Content.ReadAsByteArrayAsync(Ct));
        (decoded.Width, decoded.Height).ShouldBe((AvatarImage.Size, AvatarImage.Size));

        // The member names carry the version, so pickers know whom to fetch.
        using var names = await SendAsync(HttpMethod.Post, colleague, "api/tenants/acme/user-names", JsonContent.Create(new { ids = new[] { mona } }));
        (await names.Content.ReadFromJsonAsync<JsonElement>(Ct))[0].GetProperty("avatarVersion").GetString().ShouldBe(version);

        using var removed = await SendAsync(HttpMethod.Delete, token, Own);
        removed.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var gone = await SendAsync(HttpMethod.Get, colleague, $"api/tenants/acme/avatars/{mona}");
        gone.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_picture_is_not_shown_for_an_invitation_or_without_signing_in()
    {
        var invited = await AddAsync("nora", MembershipStatus.Invited);
        await AddAsync("sami", MembershipStatus.Active);
        await UploadAsync(await OwnTokenAsync("nora", null));
        var colleague = await OwnTokenAsync("sami", "acme");

        using var hidden = await SendAsync(HttpMethod.Get, colleague, $"api/tenants/acme/avatars/{invited}");
        hidden.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var otherTenant = await SendAsync(HttpMethod.Get, colleague, $"api/tenants/globex/avatars/{invited}");
        otherTenant.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var anonymous = await _http.GetAsync($"api/tenants/acme/avatars/{invited}", Ct);
        anonymous.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Only_a_picture_of_a_reasonable_size_is_taken()
    {
        await AddAsync("mona", MembershipStatus.Active);
        var token = await OwnTokenAsync("mona", "acme");

        using var text = await SendAsync(HttpMethod.Put, token, Own, new StringContent("<svg/>"));
        text.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var large = await SendAsync(HttpMethod.Put, token, Own, new ByteArrayContent(new byte[AvatarImage.MaxUploadBytes + 1]));
        large.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var none = await SendAsync(HttpMethod.Get, token, Own);
        none.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
}
