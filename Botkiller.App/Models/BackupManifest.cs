using System;
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace Botkiller.App.Models
{
    [DataContract]
    public sealed class BackupManifest
    {
        public BackupManifest()
        {
            Entries = new List<BackupEntry>();
        }

        [DataMember(Order = 1)]
        public string ManifestVersion { get; set; }

        [DataMember(Order = 2)]
        public DateTime CreatedUtc { get; set; }

        [DataMember(Order = 3)]
        public string MachineName { get; set; }

        [DataMember(Order = 4)]
        public string OsVersion { get; set; }

        [DataMember(Order = 5)]
        public string ToolVersion { get; set; }

        [DataMember(Order = 6)]
        public bool DryRun { get; set; }

        [DataMember(Order = 7)]
        public string BackupDirectory { get; set; }

        [DataMember(Order = 8)]
        public string RestorePointResult { get; set; }

        [DataMember(Order = 9)]
        public List<BackupEntry> Entries { get; set; }
    }
}