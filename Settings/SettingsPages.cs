namespace Super.Launcher;

// The page for each kind of tab.
internal static class SettingsPages
{
    public static readonly Dictionary<string, Func<SettingsPageContext, ISettingsPage>> Kinds = new()
    {
        [SettingsKind.File] = context => new FileSettingsPage(context),
        [SettingsKind.Overrides] = context => new OverrideSettingsPage(context),
        [SettingsKind.Curves] = context => new CurvesPage(context),
    };

    public static ISettingsPage Create(SettingsPageContext context) =>
        Kinds.TryGetValue(context.Tab.ResolvedKind, out var create)
            ? create(context)
            : new MessagePage(context, $"Unknown settings tab kind \"{context.Tab.ResolvedKind}\".");
}
