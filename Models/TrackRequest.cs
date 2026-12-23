namespace SpotGet.Models;

/// <summary>
/// Тіло POST-запиту для ендпоінтів інформації та завантаження треку чи колекції.
/// </summary>
public class TrackRequest
{
    public string Url { get; set; } = string.Empty;
    public string? Format { get; set; }
    public string? Quality { get; set; }
}

/// <summary>Supported MP3 output bitrates.</summary>
public sealed record AudioQualityInfo(string Kbps)
{
    public static readonly AudioQualityInfo K128 = new("128");
    public static readonly AudioQualityInfo K192 = new("192");
    public static readonly AudioQualityInfo K320 = new("320");

    public static bool TryParse(string? rawQuality, out AudioQualityInfo quality)
    {
        switch (rawQuality?.Trim())
        {
            case null or "":
            case "320":
                quality = K320;
                return true;
            case "128":
                quality = K128;
                return true;
            case "192":
                quality = K192;
                return true;
            default:
                quality = K320;
                return false;
        }
    }
}

/// <summary>
/// Підтримувані вихідні аудіоформати та їхні параметри.
/// </summary>
public sealed record AudioFormatInfo(string Id, string Extension, string ContentType, string Label)
{
    public static readonly AudioFormatInfo Mp3 = new("mp3", "mp3", "audio/mpeg", "MP3");
    public static readonly AudioFormatInfo Flac = new("flac", "flac", "audio/flac", "FLAC");
    public static readonly AudioFormatInfo Wav = new("wav", "wav", "audio/wav", "WAV");

    public static bool TryParse(string? rawFormat, out AudioFormatInfo format)
    {
        if (string.IsNullOrWhiteSpace(rawFormat))
        {
            format = Mp3;
            return true;
        }

        switch (rawFormat.Trim().ToLowerInvariant())
        {
            case "mp3":
                format = Mp3;
                return true;
            case "flac":
                format = Flac;
                return true;
            case "wav":
                format = Wav;
                return true;
            default:
                format = Mp3;
                return false;
        }
    }
}
