namespace MarketMind.Application.Common;

/// <summary>Request or data failed domain validation (maps to HTTP 400).</summary>
public sealed class ValidationException : Exception
{
    public ValidationException(string message) : base(message)
    {
    }
}

/// <summary>A requested resource does not exist for the current tenant (maps to HTTP 404).</summary>
public sealed class NotFoundException : Exception
{
    public NotFoundException(string message) : base(message)
    {
    }
}

/// <summary>A uniqueness constraint was violated by the persistence provider.</summary>
public sealed class DuplicateEntityException : Exception
{
    public DuplicateEntityException(string message, Exception? innerException = null) : base(message, innerException)
    {
    }
}

/// <summary>An optimistic concurrency token did not match the stored value.</summary>
public sealed class ConcurrencyConflictException : Exception
{
    public ConcurrencyConflictException(string message, Exception? innerException = null) : base(message, innerException)
    {
    }
}

/// <summary>A provider does not support a feature. Never silently weakened.</summary>
public sealed class NotSupportedFeatureException : NotSupportedException
{
    public NotSupportedFeatureException(string message) : base(message)
    {
    }
}

/// <summary>The private Python analytics service failed or returned an invalid response.</summary>
public sealed class AnalyticsServiceException : Exception
{
    public AnalyticsServiceException(string message, Exception? innerException = null) : base(message, innerException)
    {
    }
}
