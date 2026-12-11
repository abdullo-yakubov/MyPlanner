using MyPlanner.Domain.Common;

namespace MyPlanner.Domain.Location;

/// <summary>Географическая точка в градусах WGS84. Создаётся только через <see cref="Create"/>.</summary>
public sealed record GeoLocation
{
    private GeoLocation(double latitude, double longitude)
    {
        Latitude = latitude;
        Longitude = longitude;
    }

    public double Latitude { get; }

    public double Longitude { get; }

    public static Result<GeoLocation> Create(double latitude, double longitude)
    {
        if (!double.IsFinite(latitude) || latitude is < -90 or > 90)
        {
            return Result.Fail<GeoLocation>(new DomainError("location.latitude.range", "Широта должна быть от -90 до 90."));
        }

        if (!double.IsFinite(longitude) || longitude is < -180 or > 180)
        {
            return Result.Fail<GeoLocation>(new DomainError("location.longitude.range", "Долгота должна быть от -180 до 180."));
        }

        return Result.Ok(new GeoLocation(latitude, longitude));
    }
}
