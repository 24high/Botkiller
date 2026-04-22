namespace Botkiller.App.Models
{
    public sealed class ScanProgressInfo
    {
        public string Stage { get; set; }

        public string Message { get; set; }

        public int Percent { get; set; }
    }
}