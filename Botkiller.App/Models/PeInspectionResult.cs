using System.Collections.Generic;

namespace Botkiller.App.Models
{
    public sealed class PeInspectionResult
    {
        public PeInspectionResult()
        {
            Anomalies = new List<string>();
        }

        public bool IsValidPe { get; set; }

        public bool HasExecutableWritableSection { get; set; }

        public bool HasHeaderAnomaly { get; set; }

        public bool HasSizeAnomaly { get; set; }

        public IList<string> Anomalies { get; private set; }
    }
}