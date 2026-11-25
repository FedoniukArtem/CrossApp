using Api.Contracts;
using System.Text.Json;
using FluentValidation;

namespace Api.Validation;

public sealed class BookValidationFilter(IValidator<SaveBookRequest> validator) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var request = context.Arguments.OfType<SaveBookRequest>().Single();
        var result = await validator.ValidateAsync(request, context.HttpContext.RequestAborted);
        if (!result.IsValid)
        {
            var errors = result.Errors.GroupBy(error => JsonNamingPolicy.CamelCase.ConvertName(error.PropertyName))
                .ToDictionary(group => group.Key, group => group.Select(error => error.ErrorMessage).ToArray());
            return TypedResults.ValidationProblem(errors);
        }
        return await next(context);
    }
}
