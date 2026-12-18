using Microsoft.AspNetCore.Http;
using System.Runtime.ExceptionServices;

namespace Plumbum.WebApi.Filters;

public class LogicResultFilter(IList<Func<ILogicResult, object?>> customFilters) : IEndpointFilter
{
    private readonly IReadOnlyList<Func<ILogicResult, object?>> _customFilters = customFilters.AsReadOnly();

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        // If the result is not an ILogicResult, then we have nothing else to do.
        var result = await next(context);
        if(result is not ILogicResult logicResult)
            return result;

        // Run through any custom filters that have been configured.  The filters can return a modified ILogicResult
        //  which will continue to be passed down the filter chain.  If any filter returns an non-ILogicResult, we
        //  stop processing and return the value.
        foreach(var filter in _customFilters)
        {
            var filterResult = filter(logicResult);
            if (filterResult is ILogicResult newLogicResult)
                logicResult = newLogicResult;
            else
                return filterResult;
        }

        // Unrwap succesful LogicResults and return the wrapped value if there is one or an empty result if not.
        if (logicResult.Success)
            return UnwrapSuccess((ILogicSuccess)logicResult);
        // Special handling for LogicResults that indicate an unhandled exception.
        else if (logicResult is IUnhandledLogicError unhandledError)
            return UnwrapException(unhandledError);
        // Must be some other kind of error we don't have any special filter for.
        else
            return ToProblem((ILogicError)logicResult);
    }

    private static object? UnwrapSuccess(ILogicSuccess logicResult)
    {
        var genericLogicResultType = logicResult.GetType().GetInterfaces()
            .FirstOrDefault(type => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(ILogicResult<>));
        if (genericLogicResultType is not null)
            return genericLogicResultType.GetProperty(nameof(ILogicResult<>.Value))!.GetValue(logicResult);
        else
            return Results.Empty;
    }

    private static object? UnwrapException(IUnhandledLogicError unhandledError)
    {
        var ex = unhandledError.Exception;
        if (ex is not null)
        {
            // If the LogicResult has an excpetion included, rethrow it so it can be handled by any
            //  unhandled exception filters down the line.  This line throws the exception with the
            //  original call stack instead of one starting here.
            ExceptionDispatchInfo.Capture(ex).Throw();
            return null; // This line will never be reached, but is required to satisfy the compiler.
        }
        else
            // If there's no exception in the LogicResult, we make a generic 500 error response.
            return Results.InternalServerError("Unhandled Error");
    }

    private static IResult ToProblem(ILogicError error)
    {
        // If the ErrorCode is NOT_FOUND we return a 404.
        if (error.ErrorCode == ErrorCodes.NotFound)
            return Results.NotFound(error.ErrorMessage);
        if (error.ErrorCode == ErrorCodes.NotValid)
            return Results.NotFound(error.ErrorMessage);

        // Everything else gets a generic 400 response with whatever info is in ErrorMessage.
        else
            return Results.Problem(title: "Error", detail: error.ErrorMessage, statusCode: StatusCodes.Status400BadRequest);
    }
}
