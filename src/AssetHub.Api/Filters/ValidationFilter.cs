using FluentValidation;
using Microsoft.AspNetCore.Mvc.Filters;

namespace AssetHub.Api.Filters;

// Runs the FluentValidation validator for every bound action argument that has one.
public sealed class ValidationFilter : IAsyncActionFilter
{
    private readonly IServiceProvider _services;
    public ValidationFilter(IServiceProvider services) => _services = services;

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        foreach(var argument in context.ActionArguments.Values)
        {
            if (argument is null) continue;

            /*
             * The validator is resolved by the argument's runtime type, so one filter covers
             * every request DTO without a registry to keep in step.
             */
            var validatorType = typeof(IValidator<>).MakeGenericType(argument.GetType());

            if(_services.GetService(validatorType) is not IValidator validator)
            {
                continue;
            }

            var result = await validator.ValidateAsync(
                new ValidationContext<object>(argument),
                context.HttpContext.RequestAborted);

            if(!result.IsValid)
            {
                throw new ValidationException(result.Errors);
            }
        }

        await next();
    }
}
