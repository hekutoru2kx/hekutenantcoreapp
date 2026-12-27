using Hekutenantcoreapp.Application.Interfaces;
using Hekutenantcoreapp.Infrastructure.Content;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace Hekutenantcoreapp.Tests.Infrastructure;

public class AzureBlobContentStorageTests
{
    // Azurite's well-known dev connection string: lets the SDK build clients without any network.
    private const string DevStorage = "UseDevelopmentStorage=true";

    private static IConfiguration Config(string? container = null) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ContentStorage:AzureBlob:ConnectionString"] = DevStorage,
            ["ContentStorage:AzureBlob:Container"] = container,
        }).Build();

    [Fact]
    public void CreateContainerClient_Uses_The_Configured_Container()
    {
        Assert.Equal("custom", AzureBlobContentStorage.CreateContainerClient(Config("custom")).Name);
    }

    [Fact]
    public void CreateContainerClient_Defaults_To_Content()
    {
        Assert.Equal("content", AzureBlobContentStorage.CreateContainerClient(Config()).Name);
    }

    // Mirrors Program.cs's AzureBlob registration: the storage is scoped, the client a singleton,
    // so every request reuses one client instead of building a new one.
    [Fact]
    public void Scoped_Storage_Shares_One_Singleton_Client_Across_Requests()
    {
        var services = new ServiceCollection();
        services.AddSingleton(Config());
        services.AddSingleton(sp => AzureBlobContentStorage.CreateContainerClient(sp.GetRequiredService<IConfiguration>()));
        services.AddScoped(_ => Mock.Of<IContentPartitionResolver>());
        services.AddScoped<IContentStorage, AzureBlobContentStorage>();
        using var provider = services.BuildServiceProvider(validateScopes: true);

        using var first = provider.CreateScope();
        using var second = provider.CreateScope();

        Assert.NotSame(first.ServiceProvider.GetRequiredService<IContentStorage>(),
                       second.ServiceProvider.GetRequiredService<IContentStorage>());
        Assert.Same(first.ServiceProvider.GetRequiredService<Azure.Storage.Blobs.BlobContainerClient>(),
                    second.ServiceProvider.GetRequiredService<Azure.Storage.Blobs.BlobContainerClient>());
    }
}
