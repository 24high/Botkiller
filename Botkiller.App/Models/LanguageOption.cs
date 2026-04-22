using System.Globalization;

namespace Botkiller.App.Models
{
    public sealed class LanguageOption
    {
        public LanguageOption(string code, string displayName, string cultureName)
        {
            Code = code;
            DisplayName = displayName;
            Culture = CultureInfo.GetCultureInfo(cultureName);
        }

        public string Code { get; private set; }

        public string DisplayName { get; private set; }

        public CultureInfo Culture { get; private set; }

        public override string ToString()
        {
            return DisplayName;
        }
    }
}