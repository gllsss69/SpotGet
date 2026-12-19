using System.Collections.Concurrent;
using System.Text.Json;

namespace SpotGet.Services;

/// <summary>
/// Підраховує унікальних відвідувачів сайту за UUID браузера.
/// Зберігає дані у JSON-файл, щоб лічильник не скидався при перезапуску Docker.
/// </summary>
public class VisitorService
{
    private const int MaxVisitors = 5_000;
    private readonly ConcurrentDictionary<string, byte> _visitorIds = new();
    private readonly string _dataFilePath;
    private readonly object _fileLock = new();
    private readonly object _trackLock = new();

    public VisitorService()
    {
        // Зберігаємо файл у /app/data, який можна примонтувати як Docker volume
        var dataDir = Path.Combine(AppContext.BaseDirectory, "data");
        Directory.CreateDirectory(dataDir);
        _dataFilePath = Path.Combine(dataDir, "visitors.json");

        LoadFromFile();
    }

    /// <summary>
    /// Реєструє відвідувача за UUID браузера. Повертає загальну кількість унікальних відвідувачів.
    /// </summary>
    public int TrackVisitor(string? visitorId)
    {
        if (!Guid.TryParse(visitorId, out var parsedVisitorId))
            return _visitorIds.Count;

        var normalizedId = parsedVisitorId.ToString("D");
        lock (_trackLock)
        {
            if (_visitorIds.Count < MaxVisitors && _visitorIds.TryAdd(normalizedId, 0))
            {
                // Новий унікальний відвідувач — зберігаємо на диск
                SaveToFile();
            }
        }

        return _visitorIds.Count;
    }

    /// <summary>
    /// Повертає поточну кількість унікальних відвідувачів без реєстрації нового.
    /// </summary>
    public int GetCount() => _visitorIds.Count;

    private void LoadFromFile()
    {
        try
        {
            if (File.Exists(_dataFilePath))
            {
                var json = File.ReadAllText(_dataFilePath);
                var visitorIds = JsonSerializer.Deserialize<string[]>(json);
                if (visitorIds != null)
                {
                    foreach (var visitorId in visitorIds)
                    {
                        if (_visitorIds.Count >= MaxVisitors) break;
                        if (Guid.TryParse(visitorId, out var parsedVisitorId))
                            _visitorIds.TryAdd(parsedVisitorId.ToString("D"), 0);
                    }
                }
            }
        }
        catch
        {
            // Якщо файл пошкоджений, починаємо з нуля
        }
    }

    private void SaveToFile()
    {
        lock (_fileLock)
        {
            var tempPath = $"{_dataFilePath}.tmp";
            try
            {
                var json = JsonSerializer.Serialize(_visitorIds.Keys.ToArray());
                File.WriteAllText(tempPath, json);
                File.Move(tempPath, _dataFilePath, overwrite: true);
            }
            catch
            {
                try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { /* ignore */ }
                // Ігноруємо помилки запису (наприклад, недостатньо прав)
            }
        }
    }
}
