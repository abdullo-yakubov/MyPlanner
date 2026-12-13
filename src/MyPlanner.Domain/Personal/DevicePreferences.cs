using MyPlanner.Domain.Common;

namespace MyPlanner.Domain.Personal;

/// <summary>Настройки, относящиеся к этому устройству.</summary>
public sealed record DevicePreferences : IDocument
{
    public static readonly Guid SingleId = StableId.From("device-preferences");

    public Guid Id { get; init; } = SingleId;

    public bool BiometricUnlock { get; init; }
}
