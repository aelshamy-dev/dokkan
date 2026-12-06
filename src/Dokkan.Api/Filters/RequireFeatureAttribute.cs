using Dokkan.Application.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Dokkan.Api.Filters;

/// <summary>
/// Hides an endpoint when the tenant does not have the feature (add-on) enabled.
/// Use it only on read/visibility endpoints: data is always recorded, and collections are never blocked.
/// Example: [RequireFeature(FeatureCodes.ProfitReports)]
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class RequireFeatureAttribute(string featureCode) : Attribute, IAsyncActionFilter
{
    public string FeatureCode { get; } = featureCode;

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var features = context.HttpContext.RequestServices.GetRequiredService<IFeatureService>();
        if (!await features.IsEnabledAsync(FeatureCode, context.HttpContext.RequestAborted))
        {
            context.Result = new ObjectResult(new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Feature not enabled",
                Detail = $"The '{FeatureCode}' add-on is not enabled for this account.",
                Type = "feature_disabled",
            })
            { StatusCode = StatusCodes.Status403Forbidden };
            return;
        }

        await next();
    }
}
