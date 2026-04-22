using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Botkiller.App.Helpers
{
    public static class ScrollHoverHelper
    {
        public static readonly DependencyProperty EnableHostScrollHoverProperty = DependencyProperty.RegisterAttached(
            "EnableHostScrollHover",
            typeof(bool),
            typeof(ScrollHoverHelper),
            new FrameworkPropertyMetadata(false, OnEnableHostScrollHoverChanged));

        public static readonly DependencyProperty EnableNestedHoverIsolationProperty = DependencyProperty.RegisterAttached(
            "EnableNestedHoverIsolation",
            typeof(bool),
            typeof(ScrollHoverHelper),
            new FrameworkPropertyMetadata(false, OnEnableNestedHoverIsolationChanged));

        public static readonly DependencyProperty IsScrollHostHoveredProperty = DependencyProperty.RegisterAttached(
            "IsScrollHostHovered",
            typeof(bool),
            typeof(ScrollHoverHelper),
            new FrameworkPropertyMetadata(false));

        public static bool GetEnableHostScrollHover(DependencyObject element)
        {
            return element != null && (bool)element.GetValue(EnableHostScrollHoverProperty);
        }

        public static void SetEnableHostScrollHover(DependencyObject element, bool value)
        {
            if (element != null)
            {
                element.SetValue(EnableHostScrollHoverProperty, value);
            }
        }

        public static bool GetEnableNestedHoverIsolation(DependencyObject element)
        {
            return element != null && (bool)element.GetValue(EnableNestedHoverIsolationProperty);
        }

        public static void SetEnableNestedHoverIsolation(DependencyObject element, bool value)
        {
            if (element != null)
            {
                element.SetValue(EnableNestedHoverIsolationProperty, value);
            }
        }

        public static bool GetIsScrollHostHovered(DependencyObject element)
        {
            return element != null && (bool)element.GetValue(IsScrollHostHoveredProperty);
        }

        public static void SetIsScrollHostHovered(DependencyObject element, bool value)
        {
            if (element != null)
            {
                element.SetValue(IsScrollHostHoveredProperty, value);
            }
        }

        private static void OnEnableNestedHoverIsolationChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (!(d is ScrollViewer scrollViewer))
            {
                return;
            }

            if ((bool)e.NewValue)
            {
                scrollViewer.MouseEnter += ScrollViewerOnMouseEnter;
                scrollViewer.MouseLeave += ScrollViewerOnMouseLeave;
            }
            else
            {
                scrollViewer.MouseEnter -= ScrollViewerOnMouseEnter;
                scrollViewer.MouseLeave -= ScrollViewerOnMouseLeave;
            }
        }

        private static void OnEnableHostScrollHoverChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (!(d is FrameworkElement element))
            {
                return;
            }

            if ((bool)e.NewValue)
            {
                element.MouseEnter += HostElementOnMouseEnter;
                element.MouseLeave += HostElementOnMouseLeave;
            }
            else
            {
                element.MouseEnter -= HostElementOnMouseEnter;
                element.MouseLeave -= HostElementOnMouseLeave;
            }
        }

        private static void HostElementOnMouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
        {
            var host = sender as FrameworkElement;
            var scrollViewer = host == null ? null : FindDescendantScrollViewer(host);
            if (scrollViewer != null)
            {
                SetIsScrollHostHovered(scrollViewer, true);
            }
        }

        private static void HostElementOnMouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
        {
            var host = sender as FrameworkElement;
            var scrollViewer = host == null ? null : FindDescendantScrollViewer(host);
            if (scrollViewer != null)
            {
                SetIsScrollHostHovered(scrollViewer, false);
            }
        }

        private static void ScrollViewerOnMouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
        {
            var scrollViewer = sender as ScrollViewer;
            if (scrollViewer == null)
            {
                return;
            }

            SetIsScrollHostHovered(scrollViewer, true);

            var ancestor = GetAncestorScrollViewer(scrollViewer);
            while (ancestor != null)
            {
                SetIsScrollHostHovered(ancestor, false);
                ancestor = GetAncestorScrollViewer(ancestor);
            }
        }

        private static void ScrollViewerOnMouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
        {
            var scrollViewer = sender as ScrollViewer;
            if (scrollViewer == null)
            {
                return;
            }

            SetIsScrollHostHovered(scrollViewer, false);

            var ancestor = GetAncestorScrollViewer(scrollViewer);
            while (ancestor != null)
            {
                if (ancestor.IsMouseOver)
                {
                    SetIsScrollHostHovered(ancestor, true);
                    break;
                }

                ancestor = GetAncestorScrollViewer(ancestor);
            }
        }

        private static ScrollViewer GetAncestorScrollViewer(DependencyObject element)
        {
            var current = GetParent(element);
            while (current != null)
            {
                if (current is ScrollViewer scrollViewer)
                {
                    return scrollViewer;
                }

                current = GetParent(current);
            }

            return null;
        }

        private static DependencyObject GetParent(DependencyObject element)
        {
            if (element == null)
            {
                return null;
            }

            if (element is FrameworkElement frameworkElement && frameworkElement.Parent != null)
            {
                return frameworkElement.Parent;
            }

            return VisualTreeHelper.GetParent(element);
        }

        private static ScrollViewer FindDescendantScrollViewer(DependencyObject element)
        {
            if (element == null)
            {
                return null;
            }

            var childCount = VisualTreeHelper.GetChildrenCount(element);
            for (var index = 0; index < childCount; index++)
            {
                var child = VisualTreeHelper.GetChild(element, index);
                if (child is ScrollViewer scrollViewer)
                {
                    return scrollViewer;
                }

                var nested = FindDescendantScrollViewer(child);
                if (nested != null)
                {
                    return nested;
                }
            }

            return null;
        }
    }
}
