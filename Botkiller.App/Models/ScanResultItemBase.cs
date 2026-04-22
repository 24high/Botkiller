using Botkiller.App.Helpers;
using Botkiller.App.Services;
using System.Runtime.Serialization;

namespace Botkiller.App.Models
{
    [DataContract]
    [KnownType(typeof(AutorunItem))]
    [KnownType(typeof(ServiceScanResult))]
    [KnownType(typeof(RootkitFinding))]
    public abstract class ScanResultItemBase : ObservableObject
    {
        private bool isSelected;
        private string status;
        private string forceChangeStatus;

        [DataMember(Order = 1)]
        public ScanCategory Category { get; set; }

        [DataMember(Order = 2)]
        public string Mechanism { get; set; }

        [DataMember(Order = 3)]
        public string Name { get; set; }

        [DataMember(Order = 4)]
        public string SourcePath { get; set; }

        [DataMember(Order = 5)]
        public string TargetCommand { get; set; }

        [DataMember(Order = 6)]
        public string UserContext { get; set; }

        [DataMember(Order = 7)]
        public string StartType { get; set; }

        [DataMember(Order = 8)]
        public string SignatureStatus { get; set; }

        [DataMember(Order = 9)]
        public string Publisher { get; set; }

        [DataMember(Order = 10)]
        public string Sha256 { get; set; }

        [DataMember(Order = 11)]
        public string Status
        {
            get { return status; }
            set { SetProperty(ref status, value); }
        }

        [DataMember(Order = 12)]
        public int RiskScore { get; set; }

        [DataMember(Order = 13)]
        public string SuggestedAction { get; set; }

        [DataMember(Order = 14)]
        public ChangeCapability ChangeCapability { get; set; }

        [DataMember(Order = 15)]
        public string Details { get; set; }

        [DataMember(Order = 16)]
        public string Rationale { get; set; }

        [DataMember(Order = 17)]
        public string ForceChangeStatus
        {
            get { return forceChangeStatus; }
            set { SetProperty(ref forceChangeStatus, value); }
        }

        [IgnoreDataMember]
        public bool IsSelected
        {
            get { return isSelected; }
            set { SetProperty(ref isSelected, value); }
        }

        [IgnoreDataMember]
        public bool SupportsSafeApply
        {
            get { return ChangeCapability == ChangeCapability.SafeApply || ChangeCapability == ChangeCapability.BackupOnly; }
        }

        [IgnoreDataMember]
        public string LocalizedCategory
        {
            get { return LocalizationService.Instance.TranslateValue(Category.ToString()); }
        }

        [IgnoreDataMember]
        public string LocalizedMechanism
        {
            get { return LocalizationService.Instance.TranslateValue(Mechanism); }
        }

        [IgnoreDataMember]
        public string LocalizedStartType
        {
            get { return LocalizationService.Instance.TranslateValue(StartType); }
        }

        [IgnoreDataMember]
        public string LocalizedSignatureStatus
        {
            get { return LocalizationService.Instance.TranslateValue(SignatureStatus); }
        }

        [IgnoreDataMember]
        public string LocalizedStatus
        {
            get { return LocalizationService.Instance.TranslateValue(Status); }
        }

        [IgnoreDataMember]
        public string LocalizedSuggestedAction
        {
            get { return LocalizationService.Instance.TranslateValue(SuggestedAction); }
        }

        [IgnoreDataMember]
        public string LocalizedForceChangeStatus
        {
            get { return LocalizationService.Instance.TranslateValue(ForceChangeStatus); }
        }

        [IgnoreDataMember]
        public string LocalizedRationale
        {
            get { return LocalizationService.Instance.TranslateValue(Rationale); }
        }

        public void RefreshLocalization()
        {
            OnPropertyChanged(nameof(LocalizedCategory));
            OnPropertyChanged(nameof(LocalizedMechanism));
            OnPropertyChanged(nameof(LocalizedStartType));
            OnPropertyChanged(nameof(LocalizedSignatureStatus));
            OnPropertyChanged(nameof(LocalizedStatus));
            OnPropertyChanged(nameof(LocalizedSuggestedAction));
            OnPropertyChanged(nameof(LocalizedForceChangeStatus));
            OnPropertyChanged(nameof(LocalizedRationale));
        }
    }
}