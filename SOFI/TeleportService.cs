using System;
using System.Linq;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Lumina.Excel.Sheets;

namespace SOFI;

/// <summary>Teleporta para o éter (aetheryte) desbloqueado mais próximo do cônjuge, na mesma área.</summary>
public sealed unsafe class TeleportService
{
    private readonly SpouseService spouse;
    public TeleportService(SpouseService s) => spouse = s;

    public void TeleportToSpouse()
    {
        if (spouse.Source is not (SpouseSource.Nearby or SpouseSource.Party))
        {
            // TODO: com a área vinda da Lista de Amigos, escolher o éter mais próximo do centro da área.
            Plugin.Chat.PrintError("[SOFI] " + Loc.T("status_unknown"));
            return;
        }

        var territoryId = Plugin.ClientState.TerritoryType;
        var tt = Plugin.Data.GetExcelSheet<TerritoryType>().GetRow(territoryId);
        var map = tt.Map.Value;
        var markers = Plugin.Data.GetSubrowExcelSheet<MapMarker>();
        var aetherytes = Plugin.Data.GetExcelSheet<Aetheryte>();

        // posição do cônjuge em "pixels de mapa" (mesma escala dos marcadores do MapMarker)
        float scale = map.SizeFactor / 100f;
        float Px(float world, float offset) => (world + offset) * scale + 1024f;
        float sx = Px(spouse.Position.X, map.OffsetX), sy = Px(spouse.Position.Z, map.OffsetY);

        var telepo = Telepo.Instance();
        if (telepo == null) return;
        telepo->UpdateAetheryteList();

        uint bestId = 0; byte bestSub = 0; float bestD = float.MaxValue;
        for (int i = 0; i < telepo->TeleportList.Count; i++)
        {
            var info = telepo->TeleportList[i];
            if (!aetherytes.TryGetRow(info.AetheryteId, out var ae) || !ae.IsAetheryte) continue;
            if (ae.Territory.RowId != territoryId) continue;

            foreach (var sub in markers.GetRow(map.MapMarkerRange))
            {
                if (sub.DataType != 3 || sub.DataKey.RowId != ae.RowId) continue;
                float d = MathF.Sqrt(MathF.Pow(sub.X - sx, 2) + MathF.Pow(sub.Y - sy, 2));
                if (d < bestD) { bestD = d; bestId = info.AetheryteId; bestSub = info.SubIndex; }
            }
        }

        if (bestId == 0) { Plugin.Chat.PrintError("[SOFI] " + Loc.T("tp_fail")); return; }

        var name = aetherytes.GetRow(bestId).PlaceName.Value.Name.ToString();
        Plugin.Chat.Print("[SOFI] " + Loc.T("tp_nearest", name));
        telepo->Teleport(bestId, bestSub);
    }
}
