using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using HarmonyLib;
using XRL.World;
using XRL.World.QuestManagers;

namespace HallelujahJeff.QudZhWorkshopProbe
{
    [HarmonyPatch(typeof(SpreadPax), nameof(SpreadPax.Check))]
    internal static class SpreadPaxLocationPatch
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var displayName = AccessTools.Method(typeof(WorldFactory), nameof(WorldFactory.ZoneDisplayName), new[] { typeof(string) });
            var reads = code.Where(instruction => instruction.Calls(displayName)).ToArray();
            if (reads.Length != 1)
                throw new InvalidOperationException("Expected one zone display name lookup in SpreadPax.Check.");

            reads[0].opcode = OpCodes.Call;
            reads[0].operand = AccessTools.Method(typeof(SpreadPaxLocationPatch), nameof(GetPlaceKey));
            return code;
        }

        private static string GetPlaceKey(WorldFactory _, string zoneId)
        {
            if (!ZoneID.Parse(zoneId, out string world, out int worldX, out int worldY, out int x, out int y, out int z)
                || worldX < 0 || worldY < 0 || z < 0)
                return string.Empty;

            var terrain = ZoneManager.GetTerrainObjectForZone(worldX, worldY, world);
            return PlaceKey(terrain?.Blueprint, x, y, z);
        }

        // The ranges follow the named zones in the stock Worlds.xml. Depth 10 is the surface.
        // Return the saved Place: key, which SpreadPax.Check uses to finish the existing step.
        internal static string PlaceKey(string terrain, int x, int y, int z)
        {
            if (x is < 0 or > 2 || y is < 0 or > 2)
                return string.Empty;

            bool center = x == 1 && y == 1;
            return terrain switch
            {
                "TerrainJoppa" or "TerrainJoppaRuins" when z is >= 5 and <= 10 => "Joppa",
                "TerrainKyakukya" when z is >= 5 and <= 10 => "Kyakukya",
                "TerrainAsphaltMines" when z is >= 5 and <= 40 => "Asphalt Mines",
                "TerrainRustedArchway" when z is >= 5 and <= 9 || center && z is >= 10 and <= 14 => "Rusted Archway",
                "TerrainRustWell" when center && z is >= 10 and <= 13 => "Rustwell",
                "TerrainRedRock" when z is >= 5 and <= 10 || center && z is >= 11 and <= 13
                    || z == 14 && x == 1 && y >= 1 => "Red Rock",
                "TerrainGritGate" when z is >= 5 and <= 29 => "Grit Gate",
                "TerrainSixDayStilt" when z is >= 5 and <= 10 => "Six Day Stilt",
                "TerrainGolgotha" when z is >= 5 and <= 10 || center && z is >= 11 and <= 15 => "Golgotha",
                "TerrainBethesdaSusa" when z is >= 5 and <= 10 || center && z is >= 12 and <= 26
                    || z == 11 && x == 1 => "Bethesda Susa",
                "TerrainOmonporch" when z is >= 0 and <= 5 && x == 1 && y == 0 || z is >= 6 and <= 9
                    || z == 10 && (x != 0 || y != 0) => "Omonporch",
                _ => string.Empty
            };
        }
    }
}
