using System.Runtime.Serialization;

namespace Botkiller.App.Models
{
    [DataContract]
    public sealed class BackupEntry
    {
        [DataMember(Order = 1)]
        public BackupEntryType EntryType { get; set; }

        [DataMember(Order = 2)]
        public string Mechanism { get; set; }

        [DataMember(Order = 3)]
        public string Description { get; set; }

        [DataMember(Order = 4)]
        public RegistryLocation RegistryLocation { get; set; }

        [DataMember(Order = 5)]
        public string RegistryValueName { get; set; }

        [DataMember(Order = 6)]
        public string RegistryValueKind { get; set; }

        [DataMember(Order = 7)]
        public string SerializedValueData { get; set; }

        [DataMember(Order = 8)]
        public string OriginalPath { get; set; }

        [DataMember(Order = 9)]
        public string BackupPath { get; set; }

        [DataMember(Order = 10)]
        public string ServiceName { get; set; }

        [DataMember(Order = 11)]
        public string PreviousStartMode { get; set; }

        [DataMember(Order = 12)]
        public bool PreviousDelayedAutoStart { get; set; }

        [DataMember(Order = 13)]
        public string ScheduledTaskPath { get; set; }

        [DataMember(Order = 14)]
        public bool PreviousTaskEnabled { get; set; }

        [DataMember(Order = 15)]
        public string ScheduledTaskXmlPath { get; set; }

        [DataMember(Order = 16)]
        public string Notes { get; set; }

        [DataMember(Order = 17)]
        public RegistryKeyBackupSnapshot RegistryKeySnapshot { get; set; }
    }
}