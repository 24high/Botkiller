using System.Runtime.Serialization;

namespace Botkiller.App.Models
{
    [DataContract]
    public sealed class ServiceScanResult : ScanResultItemBase
    {
        [DataMember(Order = 20)]
        public string ServiceName { get; set; }

        [DataMember(Order = 21)]
        public string DisplayName { get; set; }

        [DataMember(Order = 22)]
        public string BinaryPath { get; set; }

        [DataMember(Order = 23)]
        public bool IsDriverService { get; set; }

        [DataMember(Order = 24)]
        public bool IsDelayedAutoStart { get; set; }

        [DataMember(Order = 25)]
        public bool HasDependents { get; set; }

        [DataMember(Order = 26)]
        public string Dependents { get; set; }

        [DataMember(Order = 27)]
        public ServiceCriticality Criticality { get; set; }

        [DataMember(Order = 28)]
        public string ClassificationReason { get; set; }

        [DataMember(Order = 29)]
        public string CompanyName { get; set; }
    }
}