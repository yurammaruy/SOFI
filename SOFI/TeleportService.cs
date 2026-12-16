using System;
using System.Numerics;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Lumina.Excel.Sheets;

namespace SOFI;

/// <summary>
/// Teleporta para o éter (aetheryte) JÁ LIBERADO mais próximo do cônjuge.
///  - cônjuge perto/no grupo: usa a posição exata dele;
///  - cônjuge em outra área (Lista de Amigos): usa a área dele e escolhe o éter liberado mais central daquele mapa.
/// </summary>
public sealed unsafe class TeleportService
{
    private readonly SpouseService spouse;
    public TeleportService(SpouseService s) => spouse = s;

    public void TeleportToSpouse()
    {
        bool exact = spouse.Source is SpouseSource.Nearby or SpouseSource.Party;
        uint territoryId = exact ? Plugin.ClientState.TerritoryType : spouse.Territory;
        if (territoryId == 0)
        {
            Plugin.Chat.PrintError("[SOFI] " + Loc.T("status_unknown"));
            return;
        }

        var tt = Plugin.Data.GetExcelSheet<TerritoryType>().GetRow(territoryId);
        var map = tt.Map.Value;
        var markers = Plugin.Data.GetSubrowExcelSheet<MapMarker>();
        var aetherytes = Plugin.Data.GetExcelSheet<Aetheryte>();

        // alvo em "pixels de mapa" (2048). Se a posição exata não é conhecida, usa o centro do mapa.
        float scale = map.SizeFactor / 100f;
        float Px(float world, float offset) => (world + offset) * scale + 1024f;
        var target = exact
            ? new Vector2(Px(spouse.Position.X, map.OffsetX), Px(spouse.Position.Z, map.OffsetY))
            : new Vector2(1024f, 1024f);

        var telepo = Telepo.Instance();
        if (telepo == null) return;
        telepo->UpdateAetheryteList();   // a lista só contém os éteres que o jogador já liberou

        uint bestId = 0; byte bestSub = 0; float bestD = float.MaxValue;
        for (int i = 0; i < telepo->TeleportList.Count; i++)
        {
            var info = telepo->TeleportList[i];
            if (!aetherytes.TryGetRow(info.AetheryteId, out var ae) || !ae.IsAetheryte) continue;
            if (ae.Territory.RowId != territoryId) continue;

            foreach (var sub in markers.GetRow(map.MapMarkerRange))
            {
                if (sub.DataType != 3 || sub.DataKey.RowId != ae.RowId) continue;
                float d = MathF.Sqrt(MathF.Pow(sub.X - target.X, 2) + MathF.Pow(sub.Y - target.Y, 2));
                if (d < bestD) { bestD = d; bestId = info.AetheryteId; bestSub = info.SubIndex; }
            }
        }

        // sem éter liberado dentro do próprio território (ex.: sub-área de cidade): usa o éter padrão do território
        if (bestId == 0 && tt.Aetheryte.RowId != 0)
        {
            for (int i = 0; i < telepo->TeleportList.Count; i++)
            {
                var info = telepo->TeleportList[i];
                if (info.AetheryteId == tt.Aetheryte.RowId) { bestId = info.AetheryteId; bestSub = info.SubIndex; break; }
            }
        }

        if (bestId == 0) { Plugin.Chat.PrintError("[SOFI] " + Loc.T("tp_fail")); return; }

        var name = aetherytes.GetRow(bestId).PlaceName.Value.Name.ToString();
        Plugin.Chat.Print("[SOFI] " + Loc.T("tp_nearest", name));
        telepo->Teleport(bestId, bestSub);
    }
}
