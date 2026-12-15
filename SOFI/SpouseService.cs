using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Game.ClientState.Objects.SubKinds;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;

namespace SOFI;

public enum SpouseSource { Unknown, Nearby, Party, OtherZone }

/// <summary>
/// Localiza o cônjuge. O jogo SÓ expõe posição exata de quem está:
///  - no object table (perto, ~raio de renderização), ou
///  - no seu grupo (party) na mesma área.
/// Fora disso, só dá para saber (via Lista de Amigos) a área — ver TODO abaixo.
/// </summary>
public sealed class SpouseService
{
    private readonly Configuration config;
    private DateTime nextTick = DateTime.MinValue, nextFlag = DateTime.MinValue;

    public SpouseSource Source { get; private set; }
    public Vector3 Position { get; private set; }
    public ulong ObjectId { get; private set; }
    public float Distance { get; private set; }
    public uint JobId => config.LastJobId;
    public string LocationName { get; private set; } = "";
    public List<string> Watchers { get; } = new();
    public string? SpouseLookingAt { get; private set; }   // jogador (que não é você) para quem o cônjuge está olhando
    private readonly HashSet<string> alerted = new();

    public SpouseService(Configuration c) => config = c;

    public void Update()
    {
        if (DateTime.UtcNow < nextTick) return;
        nextTick = DateTime.UtcNow.AddMilliseconds(100);

        var me = Plugin.Objects.LocalPlayer;
        Source = SpouseSource.Unknown; ObjectId = 0; Watchers.Clear(); LocationName = ""; SpouseLookingAt = null;
        if (me == null || string.IsNullOrWhiteSpace(config.SpouseName)) return;

        // 1) Perto de você
        foreach (var o in Plugin.Objects)
        {
            if (o is IPlayerCharacter pc && pc.Name.TextValue.Equals(config.SpouseName, StringComparison.OrdinalIgnoreCase))
            {
                Source = SpouseSource.Nearby; Position = pc.Position; ObjectId = pc.GameObjectId;
                SetJob(pc.ClassJob.RowId);
                SpouseLookingAt = FindLookedAt(pc, me.GameObjectId);
                break;
            }
        }

        // 2) No grupo
        if (Source == SpouseSource.Unknown)
        {
            foreach (var m in Plugin.Party)
            {
                if (m.Name.TextValue.Equals(config.SpouseName, StringComparison.OrdinalIgnoreCase))
                {
                    if (m.Territory.RowId == Plugin.ClientState.TerritoryType)
                    { Source = SpouseSource.Party; Position = m.Position; }
                    else { Source = SpouseSource.OtherZone; LocationName = PlaceOf(m.Territory.RowId); }
                    SetJob(m.ClassJob.RowId);
                    break;
                }
            }
        }

        // TODO (3): Lista de Amigos (InfoProxyFriendList) para saber a ÁREA do cônjuge quando não está
        // perto nem no grupo -> Source = OtherZone + TerritoryId, permitindo o teleporte por área.

        if (Source is SpouseSource.Nearby or SpouseSource.Party)
        {
            Distance = Vector3.Distance(me.Position, Position);
            LocationName = PlaceOf(Plugin.ClientState.TerritoryType);
            PushMapFlag(force: false);
        }

        if (config.JealousyEnabled && Source == SpouseSource.Nearby) ScanJealousy(me);
    }

    private void ScanJealousy(IPlayerCharacter me)
    {
        foreach (var o in Plugin.Objects)
        {
            if (o is not IPlayerCharacter pc) continue;
            if (pc.GameObjectId == ObjectId || pc.GameObjectId == me.GameObjectId) continue;
            if (pc.TargetObjectId != ObjectId) continue;

            var name = pc.Name.TextValue;
            Watchers.Add(name);
            if (config.JealousyAlert && alerted.Add(name))
            {
                var msg = Loc.T("jealous_alert", name);
                Plugin.Toast.ShowQuest(msg);
                Plugin.Chat.Print($"[SOFI] {msg}");
            }
        }
        alerted.RemoveWhere(n => !Watchers.Contains(n)); // permite alertar de novo se voltar a olhar
    }

    /// <summary>Atualiza a bandeira do mapa do jogo com a posição do cônjuge (aprox. 1x/seg).</summary>
    public unsafe void PushMapFlag(bool force)
    {
        if (!force && !(config.Tracking && config.UseGameFlag)) return;
        if (Source is not (SpouseSource.Nearby or SpouseSource.Party)) return;
        if (!force && DateTime.UtcNow < nextFlag) return;
        nextFlag = DateTime.UtcNow.AddSeconds(1);
        try
        {
            AgentMap.Instance()->SetFlagMapMarker(
                Plugin.ClientState.TerritoryType, Plugin.ClientState.MapId, Position.X, Position.Z);
        }
        catch (Exception e) { Plugin.Log.Warning(e, "SOFI: falha ao marcar bandeira no mapa"); }
    }

    private void SetJob(uint id)
    {
        if (id == 0 || id == config.LastJobId) return;
        config.LastJobId = id; config.Save();
    }

    private readonly Dictionary<uint, string> places = new();
    private string PlaceOf(uint territory)
    {
        if (places.TryGetValue(territory, out var n)) return n;
        try
        {
            var row = Plugin.Data.GetExcelSheet<Lumina.Excel.Sheets.TerritoryType>().GetRow(territory);
            n = row.PlaceName.Value.Name.ToString();
        }
        catch { n = ""; }
        return places[territory] = n;
    }

    /// <summary>O cônjuge só é definido marcando-o como alvo no jogo (não há campo de texto).</summary>
    public bool MarkTarget()
    {
        var me = Plugin.Objects.LocalPlayer;
        if (Plugin.Targets.Target is IPlayerCharacter p && (me == null || p.GameObjectId != me.GameObjectId))
        {
            config.SpouseName = p.Name.TextValue;
            config.LastJobId = p.ClassJob.RowId;
            config.Save();
            Plugin.Chat.Print("[SOFI] " + Loc.T("spouse_set", config.SpouseName));
            return true;
        }
        Plugin.Chat.PrintError("[SOFI] " + Loc.T("need_target"));
        return false;
    }

    private static string? FindLookedAt(IPlayerCharacter spousePc, ulong myId)
    {
        var tid = spousePc.TargetObjectId;
        if (tid == 0 || tid == 0xE0000000 || tid == myId) return null;
        foreach (var o in Plugin.Objects)
            if (o.GameObjectId == tid) return o is IPlayerCharacter t ? t.Name.TextValue : null;
        return null;
    }

    /// <summary>Remove o cônjuge marcado (nenhum fica definido).</summary>
    public void ClearSpouse()
    {
        config.SpouseName = ""; config.LastJobId = 0; config.Tracking = false; config.Save();
        Source = SpouseSource.Unknown; ObjectId = 0; LocationName = ""; SpouseLookingAt = null;
        Watchers.Clear(); alerted.Clear();
    }

    public string? TargetName() => Plugin.Targets.Target is IPlayerCharacter p ? p.Name.TextValue : null;
}
