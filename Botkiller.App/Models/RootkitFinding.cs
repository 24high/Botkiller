using System.Runtime.Serialization;

namespace Botkiller.App.Models
{
    [DataContract]
    public sealed class RootkitFinding : ScanResultItemBase
    {
        [DataMember(Order = 20)]
        public string FindingType { get; set; }

        [DataMember(Order = 21)]
        public string Evidence { get; set; }

        [DataMember(Order = 22)]
        public string CorrelatedServiceName { get; set; }

        [DataMember(Order = 23)]
        public bool HeuristicOnly { get; set; }

        [DataMember(Order = 24)]
        public string FilePath { get; set; }
    }
}