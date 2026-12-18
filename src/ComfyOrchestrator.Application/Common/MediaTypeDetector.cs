using ComfyOrchestrator.Domain.Enums;

namespace ComfyOrchestrator.Application.Common;

public static class MediaTypeDetector
{
    public static (MediaType MediaType, string MimeType, string DefaultExt) DetectMediaInfo(string filename)
    {
        var ext = Path.GetExtension(filename).ToLowerInvariant();
        return ext switch
        {
            ".png" => (MediaType.Image, "image/png", ".png"),
            ".jpg" or ".jpeg" => (MediaType.Image, "image/jpeg", ".jpg"),
            ".webp" => (MediaType.Image, "image/webp", ".webp"),
            ".gif" => (MediaType.Image, "image/gif", ".gif"),
            ".bmp" => (MediaType.Image, "image/bmp", ".bmp"),
            ".webm" => (MediaType.Video, "video/webm", ".webm"),
            ".mov" => (MediaType.Video, "video/quicktime", ".mov"),
            ".mkv" => (MediaType.Video, "video/x-matroska", ".mkv"),
            ".mp4" => (MediaType.Video, "video/mp4", ".mp4"),
            ".wav" => (MediaType.Audio, "audio/wav", ".wav"),
            ".mp3" => (MediaType.Audio, "audio/mpeg", ".mp3"),
            _ => (MediaType.Video, "video/mp4", ".mp4")
        };
    }
}
