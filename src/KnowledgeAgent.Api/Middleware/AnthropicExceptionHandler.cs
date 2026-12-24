using Anthropic.Exceptions;
using KnowledgeAgent.Api.Services;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace KnowledgeAgent.Api.Middleware;

/// <summary>
/// Milestone 7 (cost, safety, reliability) — maps Anthropic SDK exceptions to a clean,
/// typed error response instead of letting them bubble up as a raw developer-exception-page
/// 500 (the gap Milestone 1's README explicitly called out and deferred to here). Also maps
/// this project's own TokenBudgetExceededException (full-scope Milestone 7's budget cap).
/// </summary>
public sealed class AnthropicExceptionHandler : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is TokenBudgetExceededException budgetException)
        {
            httpContext.Response.StatusCode = StatusCodes.Status402PaymentRequired;
            await httpContext.Response.WriteAsJsonAsync(
                new ProblemDetails
                {
                    Status = StatusCodes.Status402PaymentRequired,
                    Title = "Token budget exceeded",
                    Detail = budgetException.Message,
                    Extensions =
                    {
                        ["currentCostUsd"] = budgetException.CurrentCostUsd,
                        ["budgetUsd"] = budgetException.BudgetUsd,
                    },
                },
                cancellationToken);
            return true;
        }

        if (exception is not AnthropicApiException anthropicException)
        {
            return false;
        }

        var statusCode = anthropicException switch
        {
            AnthropicUnauthorizedException => StatusCodes.Status502BadGateway,
            AnthropicRateLimitException => StatusCodes.Status429TooManyRequests,
            Anthropic5xxException => StatusCodes.Status503ServiceUnavailable,
            _ => StatusCodes.Status502BadGateway,
        };

        var title = anthropicException switch
        {
            AnthropicUnauthorizedException => "Anthropic rejected the request's API key",
            AnthropicRateLimitException => "Rate limited by Anthropic - back off and retry",
            Anthropic5xxException => "Anthropic is temporarily unavailable",
            _ => "The call to Anthropic's API failed",
        };

        httpContext.Response.StatusCode = statusCode;
        await httpContext.Response.WriteAsJsonAsync(
            new ProblemDetails
            {
                Status = statusCode,
                Title = title,
                Detail = anthropicException.Message,
                Extensions = { ["anthropicRequestId"] = anthropicException.RequestID },
            },
            cancellationToken);

        return true;
    }
}
