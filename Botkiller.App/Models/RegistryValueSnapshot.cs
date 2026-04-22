using Microsoft.Win32;

namespace Botkiller.App.Models
{
    public sealed class RegistryValueSnapshot
    {
        public RegistryLocation Location { get; set; }

        public string ValueName { get; set; }

        public RegistryValueKind ValueKind { get; set; }

        public object ValueData { get; set; }
    }
}