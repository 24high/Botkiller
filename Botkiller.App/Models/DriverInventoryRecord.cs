namespace Botkiller.App.Models
{
    public sealed class DriverInventoryRecord
    {
        public string ServiceName { get; set; }

        public string DisplayName { get; set; }

        public string RegistryImagePath { get; set; }

        public string WmiImagePath { get; set; }

        public string LoadedModulePath { get; set; }

        public string ResolvedFilePath { get; set; }

        public string StartMode { get; set; }

        public string ServiceType { get; set; }

        public string SignatureStatus { get; set; }

        public string Publisher { get; set; }

        public string Sha256 { get; set; }

        public bool IsLoaded { get; set; }

        public bool FileExists { get; set; }

        public bool IsBootStart { get; set; }

        public bool IsMinifilter { get; set; }

        public string MinifilterAltitude { get; set; }

        public PeInspectionResult PeInspection { get; set; }
    }
}