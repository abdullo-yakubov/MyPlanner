using MyPlanner.Domain.Common;

namespace MyPlanner.Application.Integration;

/// <summary>Коды ошибок внешних API. Сообщения не содержат URL, координат и тел ответов.</summary>
public static class ApiErrors
{
    public static DomainError Unreachable { get; } =
        new("api.unreachable", "Нет связи с сервисом. Проверьте подключение к интернету.");

    public static DomainError Timeout { get; } =
        new("api.timeout", "Сервис не ответил вовремя.");

    public static DomainError RateLimited { get; } =
        new("api.rate_limited", "Слишком много запросов. Повторите позже.");

    public static DomainError HttpError { get; } =
        new("api.http_error", "Сервис вернул ошибку.");

    public static DomainError InvalidResponse { get; } =
        new("api.invalid_response", "Сервис вернул данные неожиданного формата.");

    public static DomainError ResponseTooLarge { get; } =
        new("api.response_too_large", "Ответ сервиса превышает допустимый размер.");

    public static DomainError HostNotAllowed { get; } =
        new("api.host_not_allowed", "Адрес сервиса не разрешён политикой безопасности.");
}
