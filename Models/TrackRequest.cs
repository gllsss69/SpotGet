namespace SpotGet.Models;

/// <summary>
/// Тіло POST-запиту для ендпоінтів інформації та завантаження треку чи колекції.
/// </summary>
public class TrackRequest
{
    public string Url { get; set; } = string.Empty;
    public string? Format { get; set; }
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
