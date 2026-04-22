using System.Collections.Generic;

namespace Botkiller.App.Models
{
    public sealed class ServiceConfigurationInfo
    {
        public ServiceConfigurationInfo()
        {
            Dependencies = new List<string>();
            Dependents = new List<string>();
        }

        public string ServiceName { get; set; }

        public string DisplayName { get; set; }

        public string Description { get; set; }

        public string BinaryPath { get; set; }

        public string StartMode { get; set; }

        public bool IsDelayedAutoStart { get; set; }

        public bool IsDriverService { get; set; }

        public bool IsRunning { get; set; }

        public bool IsMicrosoftBinary { get; set; }

        public string Publisher { get; set; }

        public string CompanyName { get; set; }

        public IList<string> Dependencies { get; private set; }

        public IList<string> Dependents { get; private set; }

        public uint RawStartType { get; set; }

        public uint RawServiceType { get; set; }
    }
}