namespace MyPlanner.Domain.Common;

/// <summary>Описание ошибки без чувствительных данных. Используется вместо исключений для ожидаемых сбоев.</summary>
public sealed record DomainError(string Code, string Message)
{
    public static readonly DomainError None = new(string.Empty, string.Empty);
}

/// <summary>Результат операции без значения (Result Pattern).</summary>
public class Result
{
    protected Result(bool isSuccess, DomainError error)
    {
        if (isSuccess && error != DomainError.None)
        {
            throw new ArgumentException("Успешный результат не может содержать ошибку.", nameof(error));
        }

        if (!isSuccess && error == DomainError.None)
        {
            throw new ArgumentException("Неуспешный результат обязан содержать ошибку.", nameof(error));
        }

        IsSuccess = isSuccess;
        Error = error;
    }

    public bool IsSuccess { get; }

    public bool IsFailure => !IsSuccess;

    public DomainError Error { get; }

    public static Result Ok() => new(true, DomainError.None);

    public static Result Fail(DomainError error) => new(false, error);

    public static Result<T> Ok<T>(T value) => new(value, true, DomainError.None);

    public static Result<T> Fail<T>(DomainError error) => new(default, false, error);
}

/// <summary>Результат операции со значением.</summary>
public sealed class Result<T> : Result
{
    private readonly T? _value;

    internal Result(T? value, bool isSuccess, DomainError error)
        : base(isSuccess, error)
    {
        _value = value;
    }

    public T Value => IsSuccess
        ? _value!
        : throw new InvalidOperationException("Нельзя получить значение неуспешного результата.");
}
