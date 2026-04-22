using Botkiller.App.Helpers;

namespace Botkiller.App.Models
{
    public sealed class MechanismOption : ObservableObject
    {
        private bool isSelected;

        public string Key { get; set; }

        public string DisplayName { get; set; }

        public string Description { get; set; }

        public bool IsSelected
        {
            get { return isSelected; }
            set { SetProperty(ref isSelected, value); }
        }
    }
}