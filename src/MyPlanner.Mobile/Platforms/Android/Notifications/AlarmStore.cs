using Android.Content;
using MyPlanner.Domain.Notifications;
using Org.Json;

namespace MyPlanner.Mobile.AndroidPlatform;

/// <summary>Напоминание в виде, пригодном для хранения между запусками процесса.</summary>
internal sealed record StoredReminder(
    int Id,
    string Key,
    ReminderCategory Category,
    long AtUnixMs,
    string Title,
    string Body,
    string Route,
    bool IsSilent);

/// <summary>Параметры показа, которые нужны получателю будильника без обращения к базе.</summary>
internal sealed record StoredDisplayPreferences(bool Sound, bool Vibration, bool HideOnLockScreen);

/// <summary>
/// Список запланированных будильников в SharedPreferences. Используется org.json, а не System.Text.Json,
/// чтобы получатели будильников не зависели от рефлексии и обрезки кода.
/// </summary>
internal static class AlarmStore
{
    private const string FileName = "myplanner_alarms";
    private const string ItemsKey = "items";
    private const string SoundKey = "sound";
    private const string VibrationKey = "vibration";
    private const string HideKey = "hide";
    private static readonly object Gate = new();

    public static IReadOnlyList<StoredReminder> Load(Context context)
    {
        lock (Gate)
        {
            var raw = Prefs(context).GetString(ItemsKey, null);
            if (string.IsNullOrEmpty(raw))
            {
                return [];
            }

            try
            {
                using var array = new JSONArray(raw);
                var result = new List<StoredReminder>(array.Length());
                for (var i = 0; i < array.Length(); i++)
                {
                    using var item = array.GetJSONObject(i)!;
                    result.Add(new StoredReminder(
                        item.GetInt("id"),
                        item.GetString("key") ?? string.Empty,
                        (ReminderCategory)item.GetInt("cat"),
                        item.GetLong("at"),
                        item.GetString("title") ?? string.Empty,
                        item.GetString("body") ?? string.Empty,
                        item.GetString("route") ?? string.Empty,
                        item.GetBoolean("silent")));
                }

                return result;
            }
            catch (JSONException)
            {
                // Повреждённый список равносилен пустому: следующее перепланирование создаст его заново.
                return [];
            }
        }
    }

    public static void Save(Context context, IEnumerable<StoredReminder> reminders, StoredDisplayPreferences display)
    {
        lock (Gate)
        {
            using var array = new JSONArray();
            foreach (var r in reminders)
            {
                using var item = new JSONObject();
                item.Put("id", r.Id);
                item.Put("key", r.Key);
                item.Put("cat", (int)r.Category);
                item.Put("at", r.AtUnixMs);
                item.Put("title", r.Title);
                item.Put("body", r.Body);
                item.Put("route", r.Route);
                item.Put("silent", r.IsSilent);
                array.Put(item);
            }

            using var editor = Prefs(context).Edit()!;
            editor.PutString(ItemsKey, array.ToString());
            editor.PutBoolean(SoundKey, display.Sound);
            editor.PutBoolean(VibrationKey, display.Vibration);
            editor.PutBoolean(HideKey, display.HideOnLockScreen);
            editor.Apply();
        }
    }

    public static StoredReminder? Find(Context context, int id) => Load(context).FirstOrDefault(r => r.Id == id);

    public static void Remove(Context context, int id)
    {
        var rest = Load(context).Where(r => r.Id != id).ToArray();
        Save(context, rest, DisplayPreferences(context));
    }

    public static StoredDisplayPreferences DisplayPreferences(Context context)
    {
        var prefs = Prefs(context);
        return new StoredDisplayPreferences(
            prefs.GetBoolean(SoundKey, true),
            prefs.GetBoolean(VibrationKey, true),
            prefs.GetBoolean(HideKey, true));
    }

    private static ISharedPreferences Prefs(Context context) =>
        context.GetSharedPreferences(FileName, FileCreationMode.Private)!;
}
