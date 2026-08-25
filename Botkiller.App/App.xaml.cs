using System.ComponentModel;
using System;
using System.Windows;


namespace Botkiller.App
{
    public partial class App : Application
    {
        /// <summary>Days left in the trial, or null. The main window shows it.</summary>
        public static string TrialHint { get; private set; }

        protected override void OnStartup(StartupEventArgs e)
        {
            // Licensing first, before any window is created.
            string[] remaining;
            int? licensing = LicenseKit.Gate.HandleLicensingFlags(e.Args, out remaining);
            if (licensing.HasValue)
            {
                // Not Shutdown(): StartupUri still constructs the main window
                // after this returns, and answering --license-status must not
                // open a window, touch settings or reach for the network.
                Environment.Exit(licensing.Value);
            }

            var entitlement = LicenseKit.GuiGate.Run();
            if (!entitlement.MayRun)
            {
                Environment.Exit(1);
            }
            TrialHint = entitlement.Hint;

            base.OnStartup(e);
        }
    }
}