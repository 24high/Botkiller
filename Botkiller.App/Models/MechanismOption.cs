using Botkiller.App.Helpers;

namespace Botkiller.App.Models
{
    public sealed class MechanismOption : ObservableObject
    {
        private string displayName;
        private string description;
        private bool isSelected;

        public string Key { get; set; }

        public string DisplayNameKey { get; set; }

        public string DescriptionKey { get; set; }

        public string DisplayName
        {
            get { return displayName; }
            set { SetProperty(ref displayName, value); }
        }

        public string Description
        {
            get { return description; }
            set { SetProperty(ref description, value); }
        }

        public bool IsSelected
        {
            get { return isSelected; }
            set { SetProperty(ref isSelected, value); }
        }
    }
}