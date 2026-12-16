using System;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace SOFI;

public sealed class Plugin : IDalamudPlugin
{
    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static ICommandManager Commands { get; private set; } = null!;
    [PluginService] internal static IClientState ClientState { get; private set; } = null!;
    [PluginService] internal static IObjectTable Objects { get; private set; } = null!;
    [PluginService] internal static IPartyList Party { get; private set; } = null!;
    [PluginService] internal static ITargetManager Targets { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static IGameGui GameGui { get; private set; } = null!;
    [PluginService] internal static IChatGui Chat { get; private set; } = null!;
    [PluginService] internal static IToastGui Toast { get; private set; } = null!;
    [PluginService] internal static IDataManager Data { get; private set; } = null!;
    [PluginService] internal static ITextureProvider Textures { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;

    private const string Cmd = "/sofi";
    private const string ResetCmd = "/sofirest";

    public Configuration Config { get; }
    public SpouseService Spouse { get; }
    public TeleportService Teleport { get; }
    public ReminderService Reminder { get; }
    public CertificateService Certificate { get; }
    private readonly WindowSystem windows = new("SOFI");
    private readonly MainWindow main;
    private readonly WatchersWindow watchers;
    private readonly Overlay overlay;

    public Plugin()
    {
        Config = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        Loc.Current = Config.Language;

        Spouse = new SpouseService(Config);
        Teleport = new TeleportService(Spouse);
        Reminder = new ReminderService(Config);
        Certificate = new CertificateService(Config);
        main = new MainWindow(this);
        overlay = new Overlay(Config, Spouse);
        watchers = new WatchersWindow(this);
        overlay.OnEyesClick = () => watchers.IsOpen = !watchers.IsOpen;
        windows.AddWindow(main);
        windows.AddWindow(watchers);

        Commands.AddHandler(Cmd, new CommandInfo(OnCommand)
        {
            HelpMessage = "/sofi — janela | /sofi tp — teleportar | /sofi find — marcar no mapa",
        });

        Commands.AddHandler(ResetCmd, new CommandInfo(OnReset) { HelpMessage = "", ShowInHelp = false });

        PluginInterface.UiBuilder.Draw += Draw;
        PluginInterface.UiBuilder.OpenMainUi += () => main.IsOpen = true;
        PluginInterface.UiBuilder.OpenConfigUi += () => main.IsOpen = true;
        Framework.Update += OnUpdate;
    }

    private void OnCommand(string command, string args)
    {
        switch (args.Trim().ToLowerInvariant())
        {
            case "tp": Teleport.TeleportToSpouse(); break;
            case "find": Spouse.PushMapFlag(force: true); break;
            case "debug":
                overlay.DebugMode = (overlay.DebugMode + 1) % 4;   // 0 off · 1 auto · 2 absoluto · 3 âncora
                if (overlay.DebugMode > 0) { Config.MapPinMode = overlay.DebugMode - 1; Config.Save(); }
                Chat.Print($"[SOFI] debug {(new[] { "OFF", "ON auto", "ON absoluto", "ON âncora" })[overlay.DebugMode]} — abra o mapa (M): o pin deve ficar sobre a SUA seta | {overlay.LastInfo}");
                break;
            default: main.Toggle(); break;
        }
    }

    private void OnReset(string command, string args)
    {
        Spouse.ClearSpouse();
        Chat.Print("[SOFI] " + Loc.T("spouse_cleared"));
    }

    private void OnUpdate(IFramework _)
    {
        Spouse.Update();
        Reminder.Update();
    }

    private void Draw()
    {
        windows.Draw();
        overlay.Draw();
    }

    public void Dispose()
    {
        Framework.Update -= OnUpdate;
        PluginInterface.UiBuilder.Draw -= Draw;
        Commands.RemoveHandler(Cmd);
        Commands.RemoveHandler(ResetCmd);
        windows.RemoveAllWindows();
        overlay.Dispose();
    }
}
