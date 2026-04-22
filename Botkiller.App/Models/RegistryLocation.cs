using System.Runtime.Serialization;

namespace Botkiller.App.Models
{
    [DataContract]
    public sealed class RegistryLocation
    {
        [DataMember(Order = 1)]
        public RegistryHiveName Hive { get; set; }

        [DataMember(Order = 2)]
        public RegistryViewKind View { get; set; }

        [DataMember(Order = 3)]
        public string Path { get; set; }

        public override string ToString()
        {
            return string.Format("{0}\\{1} ({2})", Hive, Path, View);
        }
    }
}