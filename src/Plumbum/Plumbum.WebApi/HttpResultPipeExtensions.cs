using Microsoft.AspNetCore.Http;

namespace Plumbum.WebApi;

public static class HttpResultPipeExtensions
{
    public static Task<ILogicResult<T>> PipeAsCreated<T>(this Task<ILogicResult<T>> result, HttpContext httpContext)
        => result.Pipe(_ => { httpContext.Response.StatusCode = StatusCodes.Status201Created; });

    public static Task<ILogicResult> PipeAsCreated(this Task<ILogicResult> result, HttpContext httpContext)
        => result.Pipe(() => { httpContext.Response.StatusCode = StatusCodes.Status201Created; });

    public static Task<ILogicResult<T>> PipeAsAccepted<T>(this Task<ILogicResult<T>> result, HttpContext httpContext, string? location = null)
        => result.Pipe(_ => 
        { 
            httpContext.Response.StatusCode = StatusCodes.Status201Created;
            httpContext.Response.Headers.Location = location;
        });

    public static Task<ILogicResult> PipeAsAccepted(this Task<ILogicResult> result, HttpContext httpContext, string? location = null)
        => result.Pipe(() => 
        { 
            httpContext.Response.StatusCode = StatusCodes.Status201Created;
            httpContext.Response.Headers.Location = location;
        });
}

