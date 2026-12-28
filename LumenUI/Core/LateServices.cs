using Dalamud.IoC;
using Dalamud.Plugin.Services;

namespace LumenUI.Core;

/// <summary>
/// Services demandés après la connexion. LumenUI démarre avant l'affichage du jeu, et les notifications
/// l'attendent : les demander dans le constructeur pourrait bloquer le lancement.
/// </summary>
public sealed class LateServices
{
    [PluginService] public static IUnlockState Unlocks { get; private set; } = null!;
    [PluginService] public static INotificationManager Notifications { get; private set; } = null!;
    [PluginService] public static IKeyState Keys { get; private set; } = null!;

    public static bool Ready { get; private set; }

    public static void Load()
    {
        if (Ready) return;
        Services.Interface.Create<LateServices>();
        Ready = Unlocks != null && Notifications != null && Keys != null;
    }
}
