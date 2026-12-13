using System.Reflection;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace AssetHub.Application;
public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        /*
         * Picks up every AbstractValidator<T> in this assembly. New validators are wired up by
         * existing, not by editing this method
         */
        services.AddValidatorsFromAssembly(Assembly.GetExecutingAssembly(), includeInternalTypes: true);

        return services;
    }   
}
