namespace SendFile.Classes.Models
{
    public sealed class ErrorReportRequest
    {
        public string? DocumentId { get; set; }
        public string? DocumentPinCode { get; set; }
        public string? Telephone { get; set; }
        public string? Comment { get; set; }
    }
}
