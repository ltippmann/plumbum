using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Plumbum;

namespace Plumbum.WebApi.Filters;

public static class LogicResultFilterExtensions
{
    /// <summary>
    /// Add LogicResult unrwapping filter.
    /// </summary>
    /// <param name="endpoints">The endpoint or group to add the filter to.</param>
    /// <param name="configure">Provides a way to add custom LogicResult filters, usually for error handling.</param>
    /// <returns><paramref name="endpoints"/>.</returns>
    public static TBuilder AddLogicResultFilter<TBuilder>(this TBuilder endpoints, Action<LogicResultFilterConfiguration>? configure = null)
        where TBuilder : IEndpointConventionBuilder
    {
        var cfg = new LogicResultFilterConfiguration();
        if (configure is not null)
            configure(cfg);

        endpoints.AddEndpointFilter(new LogicResultFilter(cfg.Filters));

        return endpoints;
    }

    /// <summary>
    /// Add a custom LogicResult filter.  Order matters.
    /// </summary>
    /// <param name="cfg">The <see cref="LogicResultFilterConfiguration"/> to modify.</param>
    /// <param name="filter">The filter function to add.</param>
    /// <returns><paramref name="cfg"/>.</returns>
    public static LogicResultFilterConfiguration AddCustomFilter(this LogicResultFilterConfiguration cfg, Func<ILogicResult, object?> filter)
    {
        cfg.Filters.Add(filter);
        return cfg;
    }
}

public class LogicResultFilterConfiguration
{
    /// <summary>
    /// The filters that will be applied, in the order they will be applied.
    /// </summary>
    public List<Func<ILogicResult, object?>> Filters { get; } = [];
}
