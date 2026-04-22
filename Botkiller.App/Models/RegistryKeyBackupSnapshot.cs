using System.Collections.Generic;
using System.Runtime.Serialization;

namespace Botkiller.App.Models
{
    [DataContract]
    public sealed class RegistryKeyBackupSnapshot
    {
        public RegistryKeyBackupSnapshot()
        {
            Values = new List<RegistryValueBackupSnapshot>();
            SubKeys = new List<RegistryKeyBackupSnapshot>();
        }

        [DataMember(Order = 1)]
        public RegistryLocation Location { get; set; }

        [DataMember(Order = 2)]
        public List<RegistryValueBackupSnapshot> Values { get; set; }

        [DataMember(Order = 3)]
        public List<RegistryKeyBackupSnapshot> SubKeys { get; set; }
    }

    [DataContract]
    public sealed class RegistryValueBackupSnapshot
    {
        [DataMember(Order = 1)]
        public string ValueName { get; set; }

        [DataMember(Order = 2)]
        public string ValueKind { get; set; }

        [DataMember(Order = 3)]
        public string SerializedValueData { get; set; }
    }
}