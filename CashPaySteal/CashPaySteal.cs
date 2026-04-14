using SwiftlyS2.Shared;
using SwiftlyS2.Shared.Commands;
using SwiftlyS2.Shared.Convars;
using SwiftlyS2.Shared.GameEventDefinitions;
using SwiftlyS2.Shared.Misc;
using SwiftlyS2.Shared.Players;
using SwiftlyS2.Shared.Plugins;

namespace CashPaySteal;

[PluginMetadata(
    Id = "CashPaySteal",
    Name = "Cash Pay Steal",
    Author = "7ychu5",
    Version = "0.0.3",
    Description = "Pay your game cash to the other player")]
public sealed class CashPaySteal(ISwiftlyCore core) : BasePlugin(core)
{
    private bool _payToggle = true;
    private int _paySteal = 0;

    public override void Load(bool hotReload)
    {
        Core.GameEvent.HookPost<EventPlayerPing>(OnPlayerPing);
        Core.Command.RegisterCommand("pay", OnPay, helpText: "Pay cash to another player");
        Core.Command.RegisterCommand("pay_force", OnPayForce, permission: "cashpay.admin", helpText: "Force a player to pay cash to another player");
        Core.Command.RegisterCommand("pay_toggle", OnPayToggle, permission: "cashpay.admin", helpText: "Toggle the CashPay plugin");
        Core.Command.RegisterCommand("pay_steal", OnPayStealSwitch, permission: "cashpay.admin", helpText: "Configure steal behavior (0-3)");
    }

    public override void Unload()
    {
    }

    private HookResult OnPlayerPing(EventPlayerPing @event)
    {
        float pingX = @event.X;
        float pingY = @event.Y;
        float pingZ = @event.Z;

        var host = @event.UserIdPlayer;
        if (host is null || !host.IsValid || host.PlayerPawn is null)
            return HookResult.Continue;

        double minDistance = 64.0;
        IPlayer? victim = null;

        foreach (var player in Core.PlayerManager.GetAllValidPlayers())
        {
            if (player == host) continue;
            if (player.Controller.Team < Team.T) continue;

            var pawn = player.PlayerPawn;
            if (pawn is null) continue;

            var origin = pawn.AbsOrigin;
            if (origin is null) continue;

            double dist = Distance3D(origin.Value.X, origin.Value.Y, origin.Value.Z, pingX, pingY, pingZ);
            if (dist <= minDistance)
            {
                minDistance = dist;
                victim = player;
            }
        }

        if (victim is null || !victim.IsValid || victim.PlayerPawn is null)
            return HookResult.Continue;

        if (host.Controller.Team != victim.Controller.Team)
        {
            if (_paySteal == 0) Pay(host, victim, -50);
            else if (_paySteal == 1)
            {
                if (victim.PlayerPawn.Health > 0) Pay(host, victim, -50);
            }
            else if (_paySteal == 2)
            {
                if (victim.PlayerPawn.Health <= 0) Pay(host, victim, -50);
            }
        }
        else
        {
            Pay(host, victim, 100);
        }

        return HookResult.Continue;
    }

    private void OnPay(ICommandContext context)
    {
        if (!context.IsSentByPlayer || context.Sender is null || !context.Sender.IsValid)
        {
            context.Reply("[CashPay] This command can only be executed by a valid player.");
            return;
        }

        var player = context.Sender;

        if (context.Args.Length < 2)
        {
            context.Reply("[CashPay] Usage: !pay <target> <amount>");
            return;
        }

        var targets = Core.PlayerManager.FindTargettedPlayers(player, context.Args[0], TargetSearchMode.None).ToList();
        if (targets.Count == 0)
        {
            context.Reply("[CashPay] No matching client.");
            return;
        }

        if (!int.TryParse(context.Args[1], out int cashnum))
        {
            context.Reply("[CashPay] Invalid cash amount.");
            return;
        }

        foreach (var victim in targets)
        {
            if (!victim.IsValid || victim.PlayerPawn is null || victim.PlayerPawn.Health <= 0) continue;
            if (player.PlayerPawn is null || player.PlayerPawn.Health <= 0) return;

            if (cashnum <= 0)
            {
                player.ExecuteCommand("play sounds/ui/armsrace_level_down.vsnd");
                player.SendCenter("Illegal Cash number");
                return;
            }

            Pay(player, victim, cashnum);
            return;
        }
    }

    private void OnPayForce(ICommandContext context)
    {
        if (!context.IsSentByPlayer || context.Sender is null)
        {
            context.Reply("[CashPay] This command can only be executed by a player.");
            return;
        }

        if (context.Args.Length < 3)
        {
            context.Reply("[CashPay] Usage: !pay_force <giver> <receiver> <amount>");
            return;
        }

        var caller = context.Sender;
        var givers = Core.PlayerManager.FindTargettedPlayers(caller, context.Args[0], TargetSearchMode.IncludeSelf).ToList();
        var receivers = Core.PlayerManager.FindTargettedPlayers(caller, context.Args[1], TargetSearchMode.IncludeSelf).ToList();

        if (givers.Count == 0 || receivers.Count == 0)
        {
            context.Reply("[CashPay] No matching client.");
            return;
        }

        if (!int.TryParse(context.Args[2], out int cashnum))
        {
            context.Reply("[CashPay] Invalid cash amount.");
            return;
        }

        foreach (var giver in givers)
        {
            foreach (var victim in receivers)
            {
                if (!giver.IsValid || !victim.IsValid) continue;
                if (giver.PlayerPawn is null || giver.PlayerPawn.Health <= 0) continue;
                if (victim.PlayerPawn is null || victim.PlayerPawn.Health <= 0) continue;

                var giverMoney = giver.RequiredController.InGameMoneyServices;
                if (giverMoney is null) continue;

                if (cashnum <= 0)
                {
                    giver.ExecuteCommand("play sounds/ui/armsrace_level_down.vsnd");
                    giver.SendCenter("Get More Money First");
                    continue;
                }

                int actualAmount = cashnum < giverMoney.Account ? cashnum : giverMoney.Account;
                Pay(giver, victim, actualAmount);
            }
        }
    }

    private void OnPayToggle(ICommandContext context)
    {
        _payToggle = !_payToggle;
        var color = _payToggle ? Helper.ChatColors.Green : Helper.ChatColors.DarkRed;
        var status = _payToggle ? "ON" : "Off";
        Core.PlayerManager.SendChat($"[CashPay] CashPay Plugin now {color}{status}".Colored());
    }

    private void OnPayStealSwitch(ICommandContext context)
    {
        if (context.Args.Length < 1 || !int.TryParse(context.Args[0], out int val))
        {
            context.Reply("[CashPay] Usage: !pay_steal <0-3>");
            return;
        }

        _paySteal = (val < 0 || val > 3) ? 0 : val;

        var msg = _paySteal switch
        {
            0 => " You can now steal EVERYONE.",
            1 => " You can now steal only ALIVE PLAYERS.",
            2 => " You can now steal only DEAD PLAYERS.",
            3 => " You CAN'T steal anyone now.",
            _ => ""
        };

        Core.PlayerManager.SendChat($"[CashPay]{msg}");
    }

    private void Pay(IPlayer player, IPlayer victim, int cashnum)
    {
        if (!_payToggle)
        {
            player.ExecuteCommand("play sounds/ui/menu_invalid.vsnd");
            player.SendCenter("CashPay Plugin had been TurnOff");
            return;
        }

        var playerMoney = player.RequiredController.InGameMoneyServices;
        var victimMoney = victim.RequiredController.InGameMoneyServices;

        if (playerMoney is null || victimMoney is null) return;

        if (cashnum > 0 && cashnum >= playerMoney.Account) cashnum = playerMoney.Account;
        if (cashnum < 0 && cashnum * -1 >= victimMoney.Account) cashnum = victimMoney.Account * -1;

        if (cashnum == 0)
        {
            if (victimMoney.Account == 0)
            {
                victim.SendCenter("You have been bankruptcy!");
                player.SendCenter("You got no money!");
            }
            return;
        }

        playerMoney.Account -= cashnum;
        victimMoney.Account += cashnum;
        playerMoney.AccountUpdated();
        victimMoney.AccountUpdated();

        player.ExecuteCommand("play sounds/ui/armsrace_level_up_e.vsnd");
        victim.ExecuteCommand("play sounds/ui/armsrace_level_up_e.vsnd");

        if (cashnum > 0)
        {
            player.SendCenter($"Pay {victim.Name} ${cashnum}");
            victim.SendCenter($"Receive ${cashnum} from {player.Name}");
        }
        else
        {
            victim.SendCenter($"${cashnum * -1} stolen by {player.Name}");
            player.SendCenter($"Steal {victim.Name} ${cashnum * -1}");
        }
    }

    private static double Distance3D(float x1, float y1, float z1, float x2, float y2, float z2)
    {
        double a = Math.Pow(x2 - x1, 2);
        double b = Math.Pow(y2 - y1, 2);
        double c = Math.Pow(z2 - z1, 2);
        return Math.Sqrt(a + b + c);
    }
}
