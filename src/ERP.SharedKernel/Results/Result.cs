namespace ERP.SharedKernel.Results;

public class Result
{
    private readonly IReadOnlyList<Error> _errors;

    protected Result(bool isSuccess, Error error, IReadOnlyList<Error>? errors = null)
    {
        if (isSuccess && error != Error.None)
        {
            throw new InvalidOperationException("Successful result cannot carry an error.");
        }

        if (!isSuccess && error == Error.None && (errors is null || errors.Count == 0))
        {
            throw new InvalidOperationException("Failed result must carry at least one error.");
        }

        IsSuccess = isSuccess;
        Error = error;
        _errors = errors ?? (error == Error.None ? [] : [error]);
    }

    public bool IsSuccess { get; }
    public bool IsFailure => !IsSuccess;
    public Error Error { get; }
    public IReadOnlyList<Error> Errors => _errors;

    public static Result Success() => new(true, Error.None);
    public static Result Failure(Error error) => new(false, error);
    public static Result ValidationFailure(IReadOnlyList<Error> errors) =>
        new(false, errors.Count > 0 ? errors[0] : Error.Validation("validation", "Validation failed."), errors);

    public static Result<TValue> Success<TValue>(TValue value) => new(value, true, Error.None);
    public static Result<TValue> Failure<TValue>(Error error) => new(default, false, error);
    public static Result<TValue> ValidationFailure<TValue>(IReadOnlyList<Error> errors) =>
        new(default, false, errors.Count > 0 ? errors[0] : Error.Validation("validation", "Validation failed."), errors);

    public static implicit operator Result(Error error) => Failure(error);
}

public sealed class Result<TValue> : Result
{
    private readonly TValue? _value;

    internal Result(TValue? value, bool isSuccess, Error error, IReadOnlyList<Error>? errors = null)
        : base(isSuccess, error, errors)
    {
        _value = value;
    }

    public TValue Value => IsSuccess
        ? _value!
        : throw new InvalidOperationException($"Cannot access Value of a failed result ({Error.Code}: {Error.Message}).");

    public TOut Match<TOut>(Func<TValue, TOut> onSuccess, Func<Error, TOut> onFailure) =>
        IsSuccess ? onSuccess(Value) : onFailure(Error);

    public Result<TNext> Map<TNext>(Func<TValue, TNext> mapper) =>
        IsSuccess ? Success(mapper(Value)) : Failure<TNext>(Error);

    public static implicit operator Result<TValue>(TValue value) => Success(value);
    public static implicit operator Result<TValue>(Error error) => Failure<TValue>(error);
}
