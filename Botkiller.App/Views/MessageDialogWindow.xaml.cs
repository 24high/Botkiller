using Botkiller.App.Services;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Botkiller.App.Views
{
    public partial class MessageDialogWindow : Window
    {
        private readonly MessageBoxResult closeResult;

        public MessageDialogWindow(string title, string message, MessageBoxImage image, MessageBoxButton buttons, MessageBoxResult defaultResult)
        {
            InitializeComponent();

            Title = string.IsNullOrWhiteSpace(title) ? LocalizationService.Instance["app.title"] : title;
            DialogTitleText.Text = Title;
            BodyTitleText.Text = Title;
            MessageText.Text = message ?? string.Empty;
            closeResult = GetCloseResult(buttons, defaultResult);
            Result = closeResult;

            ConfigureVisuals(image);
            ConfigureButtons(buttons, defaultResult);
        }

        public MessageBoxResult Result { get; private set; }

        private void ConfigureVisuals(MessageBoxImage image)
        {
            if (image == MessageBoxImage.Warning)
            {
                IconGlyph.Text = "\uE7BA";
                IconBadge.Background = CreateBrush("#2A2417");
                IconBadge.BorderBrush = CreateBrush("#695736");
                IconGlyph.Foreground = CreateBrush("#F6E7C8");
                return;
            }

            if (image == MessageBoxImage.Error || image == MessageBoxImage.Stop || image == MessageBoxImage.Hand)
            {
                IconGlyph.Text = "\uEA39";
                IconBadge.Background = CreateBrush("#31111C");
                IconBadge.BorderBrush = CreateBrush("#7A3243");
                IconGlyph.Foreground = CreateBrush("#FFD9E0");
                return;
            }

            if (image == MessageBoxImage.Question)
            {
                IconGlyph.Text = "\uEA37";
                IconBadge.Background = CreateBrush("#1B1B3A");
                IconBadge.BorderBrush = CreateBrush("#4450A3");
                IconGlyph.Foreground = CreateBrush("#DCE4FF");
                return;
            }

            IconGlyph.Text = "\uE946";
            IconBadge.Background = CreateBrush("#1A2540");
            IconBadge.BorderBrush = CreateBrush("#31415F");
            IconGlyph.Foreground = CreateBrush("#EEF3FF");
        }

        private void ConfigureButtons(MessageBoxButton buttons, MessageBoxResult defaultResult)
        {
            var localization = LocalizationService.Instance;
            OkButton.Content = localization["common.ok"];
            YesButton.Content = localization["common.yes"];
            NoButton.Content = localization["common.no"];
            CancelButton.Content = localization["common.cancel"];

            SetButtonState(OkButton, false, false, false);
            SetButtonState(YesButton, false, false, false);
            SetButtonState(NoButton, false, false, false);
            SetButtonState(CancelButton, false, false, false);

            switch (buttons)
            {
                case MessageBoxButton.OKCancel:
                    SetButtonState(OkButton, true, defaultResult != MessageBoxResult.Cancel, false);
                    SetButtonState(CancelButton, true, defaultResult == MessageBoxResult.Cancel, defaultResult == MessageBoxResult.Cancel);
                    break;
                case MessageBoxButton.YesNo:
                    SetButtonState(YesButton, true, defaultResult != MessageBoxResult.No, false);
                    SetButtonState(NoButton, true, defaultResult == MessageBoxResult.No, defaultResult == MessageBoxResult.No);
                    break;
                case MessageBoxButton.YesNoCancel:
                    SetButtonState(YesButton, true, defaultResult == MessageBoxResult.Yes, false);
                    SetButtonState(NoButton, true, defaultResult == MessageBoxResult.No || defaultResult == MessageBoxResult.None, false);
                    SetButtonState(CancelButton, true, defaultResult == MessageBoxResult.Cancel, defaultResult == MessageBoxResult.Cancel);
                    break;
                default:
                    SetButtonState(OkButton, true, true, true);
                    break;
            }
        }

        private static void SetButtonState(Button button, bool isVisible, bool isDefault, bool isCancel)
        {
            button.Visibility = isVisible ? Visibility.Visible : Visibility.Collapsed;
            button.IsDefault = isVisible && isDefault;
            button.IsCancel = isVisible && isCancel;
        }

        private void OkButton_OnClick(object sender, RoutedEventArgs e)
        {
            CloseWithResult(MessageBoxResult.OK);
        }

        private void YesButton_OnClick(object sender, RoutedEventArgs e)
        {
            CloseWithResult(MessageBoxResult.Yes);
        }

        private void NoButton_OnClick(object sender, RoutedEventArgs e)
        {
            CloseWithResult(MessageBoxResult.No);
        }

        private void CancelButton_OnClick(object sender, RoutedEventArgs e)
        {
            CloseWithResult(MessageBoxResult.Cancel);
        }

        private void CloseButton_OnClick(object sender, RoutedEventArgs e)
        {
            CloseWithResult(closeResult);
        }

        private void TitleBar_OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            DragMove();
        }

        private void CloseWithResult(MessageBoxResult result)
        {
            Result = result;
            DialogResult = result == MessageBoxResult.OK || result == MessageBoxResult.Yes;
            Close();
        }

        private static MessageBoxResult GetCloseResult(MessageBoxButton buttons, MessageBoxResult defaultResult)
        {
            if (defaultResult != MessageBoxResult.None)
            {
                return defaultResult;
            }

            switch (buttons)
            {
                case MessageBoxButton.OKCancel:
                case MessageBoxButton.YesNoCancel:
                    return MessageBoxResult.Cancel;
                case MessageBoxButton.YesNo:
                    return MessageBoxResult.No;
                default:
                    return MessageBoxResult.OK;
            }
        }

        private static SolidColorBrush CreateBrush(string color)
        {
            return (SolidColorBrush)new BrushConverter().ConvertFromString(color);
        }
    }
}
