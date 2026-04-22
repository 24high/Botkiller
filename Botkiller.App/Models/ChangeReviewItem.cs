using Botkiller.App.Helpers;
using Botkiller.App.Services;

namespace Botkiller.App.Models
{
    public sealed class ChangeReviewItem : ObservableObject
    {
        private bool applyChange;
        private bool forceChangeRequested;

        public ChangeReviewItem(ScanResultItemBase sourceItem, ForceChangeAssessment forceAssessment)
        {
            SourceItem = sourceItem;
            applyChange = sourceItem != null && sourceItem.IsSelected;
            CanForceChange = forceAssessment != null && forceAssessment.CanForceChange;
            ForceChangeBlockReason = forceAssessment == null ? string.Empty : (forceAssessment.Reason ?? string.Empty);
        }

        public ScanResultItemBase SourceItem { get; private set; }

        public bool ApplyChange
        {
            get { return applyChange; }
            set
            {
                if (SetProperty(ref applyChange, value))
                {
                    if (!applyChange && forceChangeRequested)
                    {
                        forceChangeRequested = false;
                        OnPropertyChanged(nameof(ForceChangeRequested));
                    }

                    OnPropertyChanged(nameof(EffectiveAction));
                }
            }
        }

        public bool ForceChangeRequested
        {
            get { return forceChangeRequested; }
            set
            {
                var normalized = value && IsNotifyOnly && CanForceChange;
                if (SetProperty(ref forceChangeRequested, normalized))
                {
                    if (forceChangeRequested && !ApplyChange)
                    {
                        ApplyChange = true;
                    }

                    OnPropertyChanged(nameof(EffectiveAction));
                }
            }
        }

        public bool CanForceChange { get; private set; }

        public string ForceChangeBlockReason { get; private set; }

        public bool IsNotifyOnly
        {
            get { return SourceItem != null && !SourceItem.SupportsSafeApply; }
        }

        public string Category
        {
            get { return SourceItem == null ? string.Empty : SourceItem.LocalizedCategory; }
        }

        public string Mechanism
        {
            get { return SourceItem == null ? string.Empty : SourceItem.LocalizedMechanism; }
        }

        public string Name
        {
            get { return SourceItem == null ? string.Empty : SourceItem.Name; }
        }

        public string SourcePath
        {
            get { return SourceItem == null ? string.Empty : SourceItem.SourcePath; }
        }

        public string TargetCommand
        {
            get { return SourceItem == null ? string.Empty : SourceItem.TargetCommand; }
        }

        public string UserContext
        {
            get { return SourceItem == null ? string.Empty : SourceItem.UserContext; }
        }

        public int RiskScore
        {
            get { return SourceItem == null ? 0 : SourceItem.RiskScore; }
        }

        public string Mode
        {
            get { return SourceItem != null && SourceItem.SupportsSafeApply ? LocalizationService.Instance["review.mode.safe"] : LocalizationService.Instance["review.mode.notifyOnly"]; }
        }

        public string ForceState
        {
            get
            {
                if (SourceItem != null && SourceItem.SupportsSafeApply)
                {
                    return LocalizationService.Instance["review.forceState.notRequired"];
                }

                return CanForceChange ? LocalizationService.Instance["review.forceState.allowed"] : LocalizationService.Instance.TranslateValue(ForceChangeBlockReason);
            }
        }

        public string EffectiveAction
        {
            get
            {
                if (!ApplyChange)
                {
                    return LocalizationService.Instance["review.action.keep"];
                }

                if (SourceItem != null && SourceItem.SupportsSafeApply)
                {
                    return LocalizationService.Instance["review.action.applyAfterBackup"];
                }

                return ForceChangeRequested ? LocalizationService.Instance["review.action.forceApply"] : LocalizationService.Instance["review.action.keepNotifyOnly"];
            }
        }
    }
}