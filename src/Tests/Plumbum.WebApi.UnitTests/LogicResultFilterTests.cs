using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Plumbum;
using Plumbum.WebApi.Filters;

namespace Plumbum.WebApi.UnitTests;

[TestFixture]
public class LogicResultFilterTests
{
    [Test]
    public async Task InvokeAsync_NonLogicResult_ReturnsOriginalResult()
    {
        var expected = new object();
        var nextCalled = false;
        var invocationContext = EndpointFilterInvocationContext.Create(new DefaultHttpContext());
        var filter = new LogicResultFilter([]);

        var result = await filter.InvokeAsync(invocationContext, _ =>
        {
            nextCalled = true;
            return ValueTask.FromResult<object?>(expected);
        });

        Assert.Multiple(() =>
        {
            Assert.That(nextCalled, Is.True);
            Assert.That(result, Is.SameAs(expected));
        });
    }

    [Test]
    public async Task InvokeAsync_SuccessfulGenericResult_ReturnsValue()
    {
        var expected = "value";
        var logicResult = new Mock<ILogicResult<string>>();
        logicResult.As<ILogicSuccess>();
        logicResult.SetupGet(result => result.Success).Returns(true);
        logicResult.SetupGet(result => result.Value).Returns(expected);

        var result = await InvokeFilterAsync(logicResult.Object);

        Assert.That(result, Is.EqualTo(expected));
    }

    [Test]
    public async Task InvokeAsync_SuccessfulNonGenericResult_ReturnsEmptyResult()
    {
        var logicResult = new Mock<ILogicSuccess>();
        logicResult.SetupGet(result => result.Success).Returns(true);

        var result = await InvokeFilterAsync(logicResult.Object);
        var (context, body) = await ExecuteResultAsync(result);

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.InstanceOf<IResult>());
            Assert.That(context.Response.StatusCode, Is.EqualTo(StatusCodes.Status200OK));
            Assert.That(body, Is.Empty);
        });
    }

    [Test]
    public async Task InvokeAsync_CustomFilters_RunInOrderAndStopAtNonLogicResult()
    {
        var initial = new Mock<ILogicSuccess>();
        initial.SetupGet(result => result.Success).Returns(true);
        var replacement = new Mock<ILogicSuccess>();
        replacement.SetupGet(result => result.Success).Returns(true);
        var order = new List<int>();
        var terminal = new object();
        var filters = new List<Func<ILogicResult, object?>>
        {
            result =>
            {
                order.Add(1);
                Assert.That(result, Is.SameAs(initial.Object));
                return replacement.Object;
            },
            result =>
            {
                order.Add(2);
                Assert.That(result, Is.SameAs(replacement.Object));
                return terminal;
            },
            _ =>
            {
                order.Add(3);
                return null;
            }
        };

        var result = await InvokeFilterAsync(initial.Object, filters);

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.SameAs(terminal));
            Assert.That(order, Is.EqualTo(new[] { 1, 2 }));
        });
    }

    [Test]
    public async Task InvokeAsync_NotFoundError_ReturnsNotFoundResult()
    {
        var error = new Mock<ILogicError>();
        error.SetupGet(result => result.Success).Returns(false);
        error.SetupGet(result => result.ErrorCode).Returns(ErrorCodes.NotFound);
        error.SetupGet(result => result.ErrorMessage).Returns("missing");

        var result = await InvokeFilterAsync(error.Object);
        var (context, body) = await ExecuteResultAsync(result);

        Assert.Multiple(() =>
        {
            Assert.That(context.Response.StatusCode, Is.EqualTo(StatusCodes.Status404NotFound));
            Assert.That(body, Does.Contain("missing"));
        });
    }

    [Test]
    public async Task InvokeAsync_OtherError_ReturnsBadRequestProblemDetails()
    {
        var error = new Mock<ILogicError>();
        error.SetupGet(result => result.Success).Returns(false);
        error.SetupGet(result => result.ErrorCode).Returns("INVALID");
        error.SetupGet(result => result.ErrorMessage).Returns("invalid request");

        var result = await InvokeFilterAsync(error.Object);
        var (context, body) = await ExecuteResultAsync(result);
        using var problem = JsonDocument.Parse(body);

        Assert.Multiple(() =>
        {
            Assert.That(context.Response.StatusCode, Is.EqualTo(StatusCodes.Status400BadRequest));
            Assert.That(problem.RootElement.GetProperty("title").GetString(), Is.EqualTo("Error"));
            Assert.That(problem.RootElement.GetProperty("status").GetInt32(), Is.EqualTo(StatusCodes.Status400BadRequest));
            Assert.That(problem.RootElement.GetProperty("detail").GetString(), Is.EqualTo("invalid request"));
        });
    }

    [Test]
    public void InvokeAsync_UnhandledErrorWithException_RethrowsOriginalExceptionAndStack()
    {
        var exception = CreateOriginalException();
        var originalStack = exception.StackTrace;
        var error = new Mock<IUnhandledLogicError>();
        error.SetupGet(result => result.Success).Returns(false);
        error.SetupGet(result => result.Exception).Returns(exception);

        var thrown = Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await InvokeFilterAsync(error.Object));

        Assert.Multiple(() =>
        {
            Assert.That(thrown, Is.SameAs(exception));
            Assert.That(thrown!.StackTrace, Does.Contain(nameof(CreateOriginalException)));
            Assert.That(originalStack, Does.Contain(nameof(CreateOriginalException)));
        });
    }

    [Test]
    public async Task InvokeAsync_UnhandledErrorWithoutException_ReturnsInternalServerError()
    {
        var error = new Mock<IUnhandledLogicError>();
        error.SetupGet(result => result.Success).Returns(false);
        error.SetupGet(result => result.Exception).Returns((Exception?)null);

        var result = await InvokeFilterAsync(error.Object);
        var (context, body) = await ExecuteResultAsync(result);

        Assert.Multiple(() =>
        {
            Assert.That(context.Response.StatusCode, Is.EqualTo(StatusCodes.Status500InternalServerError));
            Assert.That(body, Does.Contain("Unhandled Error"));
        });
    }

    private static ValueTask<object?> InvokeFilterAsync(
        object? endpointResult,
        IList<Func<ILogicResult, object?>>? customFilters = null)
    {
        var invocationContext = EndpointFilterInvocationContext.Create(new DefaultHttpContext());
        var filter = new LogicResultFilter(customFilters ?? []);
        return filter.InvokeAsync(invocationContext, _ => ValueTask.FromResult(endpointResult));
    }

    private static async Task<(DefaultHttpContext Context, string Body)> ExecuteResultAsync(object? result)
    {
        Assert.That(result, Is.InstanceOf<IResult>());
        var context = new DefaultHttpContext();
        using var services = new ServiceCollection()
            .AddLogging()
            .AddProblemDetails()
            .BuildServiceProvider();
        context.RequestServices = services;
        await using var body = new MemoryStream();
        context.Response.Body = body;
        await ((IResult)result!).ExecuteAsync(context);
        body.Position = 0;
        using var reader = new StreamReader(body);
        return (context, await reader.ReadToEndAsync());
    }

    private static Exception CreateOriginalException()
    {
        try
        {
            throw new InvalidOperationException("original");
        }
        catch (InvalidOperationException exception)
        {
            return exception;
        }
    }
}
