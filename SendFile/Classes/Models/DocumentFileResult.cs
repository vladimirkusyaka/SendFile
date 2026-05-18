namespace SendFile.Classes.Models
{
    public class DocumentFileResult
    {
        public int Id { get; init; }
        public string FileName { get; init; } = "result.png";
        public string ContentType { get; init; } = "application/octet-stream";
        public byte[] Content { get; init; } = Array.Empty<byte>();
    }
}
