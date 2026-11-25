using Core;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Api.Errors;

public sealed class ApiExceptionHandler(ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception error, CancellationToken ct)
    {
        ProblemDetails problem;
        if (error is DomainException)
        {
            problem = new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Конфлікт правил бібліотеки",
                Detail = error.Message
            };
        }
        else if (error is BadHttpRequestException badRequest)
        {
            problem = new HttpValidationProblemDetails(new Dictionary<string, string[]>
            {
                ["body"] = ["Перевірте JSON, типи полів і заголовок Content-Type."]
            })
            {
                Status = badRequest.StatusCode,
                Title = "Некоректний HTTP-запит"
            };
        }
        else
        {
            logger.LogError(error, "Неочікувана помилка HTTP API");
            problem = new ProblemDetails
            {
                Status = StatusCodes.Status500InternalServerError,
                Title = "Внутрішня помилка сервера",
                Detail = "Спробуйте повторити запит пізніше."
            };
        }
        problem.Instance = context.Request.Path;
        context.Response.StatusCode = problem.Status!.Value;
        await context.Response.WriteAsJsonAsync(problem, problem.GetType(), options: null,
            contentType: "application/problem+json", cancellationToken: ct);
        return true;
    }
}
