using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;
using Plumbum;
using Plumbum.WebApi.OpenApi;

namespace Plumbum.WebApi.UnitTests;

[TestFixture]
public class OpenApiExtensionsTests
{
    [Test]
    public async Task AddLogicResultTransformer_UsesGenericValueTypeAsSchema()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddEndpointsApiExplorer();
        builder.Services.AddOpenApi(options => options.AddLogicResultTransformer());
        await using var app = builder.Build();
        app.MapGet("/value", () => Task.FromResult<ILogicResult<TestValue>>(null!));
        await app.StartAsync();

        var provider = app.Services.GetRequiredKeyedService<IOpenApiDocumentProvider>("v1");
        var document = await provider.GetOpenApiDocumentAsync();
        var responseSchema = document.Paths["/value"].Operations[HttpMethod.Get]!
            .Responses["200"]!.Content["application/json"]!.Schema!;

        Assert.That(responseSchema.AllOf, Has.Count.EqualTo(1));
        Assert.That(responseSchema.AllOf.Single(), Is.InstanceOf<OpenApiSchemaReference>());
        var valueSchemaReference = (OpenApiSchemaReference)responseSchema.AllOf.Single();
        Assert.That(valueSchemaReference.Reference.Id, Is.EqualTo(nameof(TestValue)));
        Assert.That(document.Components.Schemas[nameof(TestValue)].Properties, Contains.Key("name"));
    }

    private sealed record TestValue(string Name);
}
