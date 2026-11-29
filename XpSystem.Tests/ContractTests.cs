using System.Net;
using System.Net.Http.Json;
using Xunit;

namespace XpSystem.Tests;

public record PlayerDto(int Id, string Name, int Xp, int Level, string UserId);

public class ContractTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public ContractTests(ApiFactory factory) => _factory = factory;

    private HttpClient Client(string userId, params string[] roles)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-UserId", userId);
        if (roles.Length > 0)
            client.DefaultRequestHeaders.Add("X-Test-Roles", string.Join(",", roles));
        return client;
    }

    [Fact]
    public async Task Request_WithoutToken_Returns401()
    {
        var client = _factory.CreateClient();

        var response = await client.GetAsync("/api/players");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task NewUser_GetsEmptyPlayerList()
    {
        var client = Client($"fresh-{Guid.NewGuid()}", "user");

        var response = await client.GetAsync("/api/players");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var players = await response.Content.ReadFromJsonAsync<List<PlayerDto>>();
        Assert.Empty(players!);
    }

    [Fact]
    public async Task CreatedPlayer_IsOwnedByTokenSubject()
    {
        var sub = $"alice-{Guid.NewGuid()}";
        var client = Client(sub, "user");

        var post = await client.PostAsJsonAsync("/api/players", new { name = "Hero" });
        var created = await post.Content.ReadFromJsonAsync<PlayerDto>();

        Assert.Equal(HttpStatusCode.OK, post.StatusCode);
        Assert.NotNull(created);
        Assert.Equal(sub, created!.UserId);

        var mine = await (await client.GetAsync("/api/players"))
            .Content.ReadFromJsonAsync<List<PlayerDto>>();
        Assert.Single(mine!);
        Assert.Equal(created.Id, mine![0].Id);
    }

    [Fact]
    public async Task OtherUser_CannotReadOrDeleteAlienPlayer()
    {
        var alice = Client($"alice-{Guid.NewGuid()}", "user");
        var created = await (await alice.PostAsJsonAsync("/api/players", new { name = "Hero" }))
            .Content.ReadFromJsonAsync<PlayerDto>();

        var bob = Client($"bob-{Guid.NewGuid()}", "user");

        var read = await bob.GetAsync($"/api/players/{created!.Id}");
        var delete = await bob.DeleteAsync($"/api/players/{created.Id}");

        Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, delete.StatusCode);
    }

    [Fact]
    public async Task AdminEndpoint_IsForbiddenForRegularUser()
    {
        var client = Client($"bob-{Guid.NewGuid()}", "user");

        var response = await client.GetAsync("/api/admin/players");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task AdminEndpoint_IsAllowedForAdmin()
    {
        var client = Client($"alice-{Guid.NewGuid()}", "user", "admin");

        var response = await client.GetAsync("/api/admin/players");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var players = await response.Content.ReadFromJsonAsync<List<PlayerDto>>();
        Assert.NotNull(players);
    }
}
