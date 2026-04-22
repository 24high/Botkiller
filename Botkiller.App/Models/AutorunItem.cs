using System.Runtime.Serialization;

namespace Botkiller.App.Models
{
    [DataContract]
    public sealed class AutorunItem : ScanResultItemBase
    {
        [DataMember(Order = 20)]
        public string MechanismKey { get; set; }

        [DataMember(Order = 21)]
        public AutorunItemType ItemType { get; set; }

        [DataMember(Order = 22)]
        public RegistryLocation RegistryLocation { get; set; }

        [DataMember(Order = 23)]
        public string RegistryValueName { get; set; }

        [DataMember(Order = 24)]
        public string RegistryValueKind { get; set; }

        [DataMember(Order = 25)]
        public string SerializedValueData { get; set; }

        [DataMember(Order = 26)]
        public string OriginalFilePath { get; set; }

        [DataMember(Order = 27)]
        public string ScheduledTaskPath { get; set; }

        [DataMember(Order = 28)]
        public bool? ScheduledTaskWasEnabled { get; set; }

        [DataMember(Order = 29)]
        public string ServiceName { get; set; }

        [DataMember(Order = 30)]
        public bool Hidden { get; set; }

        [DataMember(Order = 31)]
        public bool HighRiskChange { get; set; }
    }
}