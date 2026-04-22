namespace Botkiller.App.Models
{
    public enum ScanCategory
    {
        Autorun,
        Service,
        Driver,
        Rootkit,
        Warning
    }

    public enum ChangeCapability
    {
        SafeApply,
        BackupOnly,
        ScanOnly
    }

    public enum SuggestedActionKind
    {
        Keep,
        Disable,
        Remove,
        Quarantine,
        ReviewManually,
        RestoreDefault
    }

    public enum ServiceTuningLevel
    {
        Off,
        Low,
        Medium,
        High
    }

    public enum RegistryHiveName
    {
        LocalMachine,
        CurrentUser,
        Users,
        ClassesRoot
    }

    public enum RegistryViewKind
    {
        Default,
        Registry32,
        Registry64
    }

    public enum BackupEntryType
    {
        RegistryValue,
        RegistryMultiStringValue,
        RegistryKeyTree,
        FileMove,
        ScheduledTask,
        ServiceConfiguration,
        RestorePoint,
        Note
    }

    public enum AutorunItemType
    {
        RegistryValue,
        RegistryMultiStringEntry,
        StartupFolderFile,
        ScheduledTask,
        Service,
        WmiSubscription,
        DriverService,
        StartupApprovedState,
        RegistrySubKey,
        AppxStartupTask
    }

    public enum ServiceCriticality
    {
        Critical,
        Protected,
        OptionalWindows,
        ThirdParty,
        Driver,
        Unknown
    }

    public enum SignatureState
    {
        Unknown,
        Valid,
        Unsigned,
        Invalid,
        Revoked,
        Error,
        HeuristicTestSigned
    }
}