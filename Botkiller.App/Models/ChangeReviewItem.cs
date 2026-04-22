using Botkiller.App.Helpers;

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
            get { return SourceItem == null ? string.Empty : SourceItem.Category.ToString(); }
        }

        public string Mechanism
        {
            get { return SourceItem == null ? string.Empty : SourceItem.Mechanism; }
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
            get { return SourceItem != null && SourceItem.SupportsSafeApply ? "Automatisch / reversibel" : "Notify-only"; }
        }

        public string ForceState
        {
            get
            {
                if (SourceItem != null && SourceItem.SupportsSafeApply)
                {
                    return "Nicht erforderlich";
                }

                return CanForceChange ? "Erzwingen nach Warnung möglich" : ForceChangeBlockReason;
            }
        }

        public string EffectiveAction
        {
            get
            {
                if (!ApplyChange)
                {
                    return "Beibehalten";
                }

                if (SourceItem != null && SourceItem.SupportsSafeApply)
                {
                    return "Nach Backup anwenden";
                }

                return ForceChangeRequested ? "Erzwungen anwenden" : "Beibehalten (notify-only ohne Erzwingen)";
            }
        }
    }
}