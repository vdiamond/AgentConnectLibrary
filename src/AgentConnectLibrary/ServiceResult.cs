namespace AgentConnectLibrary;

/// <summary>
/// The result of one Services call. <see cref="IsSuccess"/> is true when <see cref="Error"/> is null.
/// </summary>
/// <typeparam name="T">The success value type.</typeparam>
public sealed class ServiceResult<T>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ServiceResult{T}"/> class.
    /// </summary>
    /// <param name="result">The success value. It may be null.</param>
    /// <param name="error">The error text. Null means success.</param>
    public ServiceResult(T? result, string? error = null)
    {
        Result = result;
        Error = error;
    }

    /// <summary>Gets the success value. It may be null.</summary>
    public T? Result { get; }

    /// <summary>Gets the error text. Null means success.</summary>
    public string? Error { get; }

    /// <summary>Gets whether <see cref="Error"/> is null.</summary>
    public bool IsSuccess
    {
        get { return Error == null; }
    }
}
