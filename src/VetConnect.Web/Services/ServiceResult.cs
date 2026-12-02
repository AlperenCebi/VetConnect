namespace VetConnect.Web.Services;

// Ortak uygulama servislerinin MVC, REST API ve MCP katmanlarına
// tek tip ve öngörülebilir sonuç döndürmesini sağlar.
public enum ServiceStatusCode
{
    Ok = 200,
    ValidationError = 400,
    Unauthorized = 401,
    Forbidden = 403,
    NotFound = 404,
    Conflict = 409
}

public class ServiceResult
{
    public bool Succeeded { get; protected init; }

    public ServiceStatusCode StatusCode { get; protected init; }

    public string? ErrorMessage { get; protected init; }

    public IReadOnlyList<string> Errors { get; protected init; } = [];

    public static ServiceResult Success() => new()
    {
        Succeeded = true,
        StatusCode = ServiceStatusCode.Ok
    };

    public static ServiceResult Failure(
        ServiceStatusCode statusCode,
        string errorMessage,
        IEnumerable<string>? errors = null)
    {
        var errorList = errors?.Where(e => !string.IsNullOrWhiteSpace(e)).Distinct().ToList()
            ?? new List<string>();

        if (errorList.Count == 0 && !string.IsNullOrWhiteSpace(errorMessage))
        {
            errorList.Add(errorMessage);
        }

        return new ServiceResult
        {
            Succeeded = false,
            StatusCode = statusCode,
            ErrorMessage = errorMessage,
            Errors = errorList
        };
    }
}

public sealed class ServiceResult<T> : ServiceResult
{
    public T? Data { get; private init; }

    public static ServiceResult<T> Success(T data) => new()
    {
        Succeeded = true,
        StatusCode = ServiceStatusCode.Ok,
        Data = data
    };

    public new static ServiceResult<T> Failure(
        ServiceStatusCode statusCode,
        string errorMessage,
        IEnumerable<string>? errors = null)
    {
        var errorList = errors?.Where(e => !string.IsNullOrWhiteSpace(e)).Distinct().ToList()
            ?? new List<string>();

        if (errorList.Count == 0 && !string.IsNullOrWhiteSpace(errorMessage))
        {
            errorList.Add(errorMessage);
        }

        return new ServiceResult<T>
        {
            Succeeded = false,
            StatusCode = statusCode,
            ErrorMessage = errorMessage,
            Errors = errorList
        };
    }
}
