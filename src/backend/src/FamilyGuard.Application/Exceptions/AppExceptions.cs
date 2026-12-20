namespace FamilyGuard.Application.Exceptions;

public class AppException : Exception
{
    public int StatusCode { get; }
    public string Code { get; }

    protected AppException(int statusCode, string code, string message) : base(message)
    {
        StatusCode = statusCode;
        Code = code;
    }
}

public sealed class ValidationException(string message) : AppException(422, "VALIDATION_ERROR", message);

public sealed class UnauthorizedException(string message) : AppException(401, "UNAUTHORIZED", message);

public sealed class ForbiddenException(string message) : AppException(403, "FORBIDDEN", message);

public sealed class ConflictException(string message) : AppException(409, "CONFLICT", message);

public sealed class NotFoundException(string message) : AppException(404, "NOT_FOUND", message);
