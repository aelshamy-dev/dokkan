using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Dokkan.Application.Auth;
using Dokkan.Application.Subscriptions;
using Dokkan.Domain.Enums;

namespace Dokkan.Api.IntegrationTests;

/// <summary>A signed-in merchant: an HttpClient with its bearer token plus JSON helpers.</summary>
public sealed class Merchant(HttpClient client, AuthResponse auth)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    public HttpClient Client { get; } = client;
    public AuthResponse Auth { get; } = auth;
    public int TenantId => Auth.User.TenantId!.Value;

    public async Task<T> GetAsync<T>(string url)
    {
        var response = await Client.GetAsync(url);
        await EnsureOk(response);
        return (await response.Content.ReadFromJsonAsync<T>(Json))!;
    }

    public async Task<T> PostAsync<T>(string url, object body)
    {
        var response = await Client.PostAsJsonAsync(url, body, Json);
        await EnsureOk(response);
        return (await response.Content.ReadFromJsonAsync<T>(Json))!;
    }

    public async Task<T> PutAsync<T>(string url, object body)
    {
        var response = await Client.PutAsJsonAsync(url, body, Json);
        await EnsureOk(response);
        return (await response.Content.ReadFromJsonAsync<T>(Json))!;
    }

    public Task<HttpResponseMessage> PostRawAsync(string url, object body) => Client.PostAsJsonAsync(url, body, Json);

    /// <summary>A tiny valid PNG, as a transfer screenshot.</summary>
    public static readonly byte[] Screenshot = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    /// <summary>POST /api/subscription/confirm as the subscription page sends it (multipart, optional screenshot).</summary>
    public Task<HttpResponseMessage> ConfirmSubscriptionRawAsync(BillingCycle cycle, IEnumerable<string> addOnCodes, byte[]? proof, string proofName = "transfer.png")
    {
        var form = new MultipartFormDataContent { { new StringContent(cycle.ToString()), "billingCycle" } };
        foreach (var code in addOnCodes)
        {
            form.Add(new StringContent(code), "addOnCodes");
        }

        if (proof is not null)
        {
            form.Add(new ByteArrayContent(proof), "proof", proofName);
        }

        return Client.PostAsync("/api/subscription/confirm", form);
    }

    public async Task<SubscriptionDto> ConfirmSubscriptionAsync(BillingCycle cycle, params string[] addOnCodes)
    {
        var response = await ConfirmSubscriptionRawAsync(cycle, addOnCodes, Screenshot);
        await EnsureOk(response);
        return (await response.Content.ReadFromJsonAsync<SubscriptionDto>(Json))!;
    }

    public Task<HttpResponseMessage> PutRawAsync(string url, object body) => Client.PutAsJsonAsync(url, body, Json);

    private static async Task EnsureOk(HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
        {
            Assert.Fail($"{(int)response.StatusCode} {response.RequestMessage?.Method} {response.RequestMessage?.RequestUri}: {await response.Content.ReadAsStringAsync()}");
        }
    }
}

public static class FactoryExtensions
{
    public const string Password = "Passw0rd123";

    public static async Task<Merchant> RegisterMerchantAsync(this ApiFactory factory, string business = "Test shop")
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterTenantRequest(business, "Owner " + business, $"{Guid.NewGuid():N}@test.local", "01000000000", Password));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var auth = (await response.Content.ReadFromJsonAsync<AuthResponse>(Merchant.Json))!;
        return factory.ClientFor(auth);
    }

    public static async Task<Merchant> LoginAsync(this ApiFactory factory, string email, string password)
    {
        var response = await factory.CreateClient().PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return factory.ClientFor((await response.Content.ReadFromJsonAsync<AuthResponse>(Merchant.Json))!);
    }

    public static Merchant ClientFor(this ApiFactory factory, AuthResponse auth)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return new Merchant(client, auth);
    }
}
