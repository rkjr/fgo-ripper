namespace FgoRipper.Core;

/// <summary>Base type for failures this library reports.</summary>
public class FgoException : Exception
{
    public FgoException()
    {
    }

    public FgoException(string message)
        : base(message)
    {
    }

    public FgoException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>A payload did not have the shape the format requires.</summary>
public class FgoFormatException : FgoException
{
    public FgoFormatException()
    {
    }

    public FgoFormatException(string message)
        : base(message)
    {
    }

    public FgoFormatException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>The game server rejected a request or answered with an unexpected state.</summary>
public class FgoServerException : FgoException
{
    public FgoServerException()
    {
    }

    public FgoServerException(string message)
        : base(message)
    {
    }

    public FgoServerException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
