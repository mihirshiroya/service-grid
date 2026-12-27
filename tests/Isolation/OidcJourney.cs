using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

public class OidcJourney
{
    const string Authority = "https://login.example.invalid";
    private sealed class Provider(SecurityKey key) : HttpMessageHandler
    {
        public string? Nonce;
        public string? Challenge;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Assert.Equal(Authority + "/token", request.RequestUri!.AbsoluteUri);
            var form = QueryHelpers.ParseQuery(await request.Content!.ReadAsStringAsync(ct));
            Assert.Equal("fixture-code", form["code"].ToString());
            Assert.Equal(Challenge, Base64UrlEncoder.Encode(SHA256.HashData(Encoding.ASCII.GetBytes(form["code_verifier"].ToString()))));
            var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
            {
                Issuer = Authority,
                Audience = "test-client",
                Expires = DateTime.UtcNow.AddMinutes(5),
                Claims = new Dictionary<string, object> { { "sub", "test-owner" }, { "nonce", Nonce! }, { "amr", new[] { "mfa" } } },
                SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.RsaSha256)
            });
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new { access_token = "synthetic", id_token = token, token_type = "Bearer", expires_in = 300 }) };
        }
    }
    [Fact]
    public async Task CodeFlowCreatesAnMfaSessionForCompanySetup()
    {
        using var rsa = RSA.Create(2048);
        var key = new RsaSecurityKey(rsa) { KeyId = "test-signing-key" };
        using var provider = new Provider(key);
        using var backchannel = new HttpClient(provider);
        await using var host = new WebApplicationFactory<Program>();
        await using var app = host.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Oidc:Authority", Authority).UseSetting("Oidc:ClientId", "test-client").UseSetting("Oidc:ClientSecret", "fixture");
            builder.ConfigureServices(services => services.Configure<OpenIdConnectOptions>("OpenIdConnect", options =>
            {
                options.Configuration = new OpenIdConnectConfiguration { Issuer = Authority, AuthorizationEndpoint = Authority + "/authorize", TokenEndpoint = Authority + "/token" };
                options.Configuration.SigningKeys.Add(key);
                options.Backchannel = backchannel;
            }));
        });
        using var client = app.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var challenge = await client.GetAsync("/auth/login");
        Assert.Equal(HttpStatusCode.Redirect, challenge.StatusCode);
        Assert.Equal(Authority + "/authorize", challenge.Headers.Location!.GetLeftPart(UriPartial.Path));
        var query = QueryHelpers.ParseQuery(challenge.Headers.Location.Query);
        Assert.Equal("code", query["response_type"].ToString());
        Assert.Equal("S256", query["code_challenge_method"].ToString());
        provider.Nonce = query["nonce"]; provider.Challenge = query["code_challenge"];
        var login = await client.PostAsync("/signin-oidc", new FormUrlEncodedContent(new Dictionary<string, string> { { "state", query["state"].ToString() }, { "code", "fixture-code" } }));
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        Assert.Contains(login.Headers.GetValues("Set-Cookie"), cookie => cookie.StartsWith("__Host-ServiceGrid=") && cookie.Contains("secure") && cookie.Contains("httponly"));
        var csrf = await client.GetFromJsonAsync<Dictionary<string, string>>("/api/v1/session/csrf");
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", csrf!["token"]);
        client.DefaultRequestHeaders.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var setup = await client.PostAsJsonAsync("/api/v1/companies/", new SetupCompany("OIDC branch", "Synthetic Ltd"));
        Assert.True(setup.IsSuccessStatusCode, await setup.Content.ReadAsStringAsync());
        (await client.PostAsync("/api/v1/session/logout", null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/workspace")).StatusCode);
    }
}
