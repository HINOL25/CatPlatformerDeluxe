using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>
/// Inteligentny RuleTile dla Biomu 1 (BiomeAutoRuleTile), który podczas malowania i wycierania
/// automatycznie dobiera trawę na górze, kamienny sufit, krawędzie boczne, cienkie platformy/filary
/// oraz gładkie narożniki wewnętrzne.
///
/// JAK DZIAŁA:
/// - Dziedziczy po standardowym Unity RuleTile (pakiet com.unity.2d.tilemap.extras).
/// - Gdy 'mergeWithAnyTile = true' (domyślnie), reguła Neighbor.This (zielona strzałka) dopasowuje się
///   do KAŻDEGO niepustego kafelka na tej samej Tilemapie — dzięki czemu możesz płynnie domalowywać
///   nowe ściany/platformy również obok starszych statycznych kafelków (np. w WorldMap.unity)!
/// - Reguła Neighbor.NotThis (czerwony X) wymaga pustego powietrza (tile == null).
/// - Jest czystym zasobem graficzno-kolizyjnym (w pełni zgodnym z netcodem / Steam Remote Play Together).
///
/// JAK EDYTOWAĆ:
/// - Kliknij asset 'Assets/Tiles/Biome1_RuleTile.asset' w oknie Project, aby podejrzeć lub zmienić
///   poszczególne reguły sąsiedztwa (Tiling Rules) w Inspektorze.
/// - Aby odbudować wszystkie reguły i paletę od nowa, użyj menu:
///   CatPlatformer -> Create Biome1 RuleTile & Tile Palette.
/// </summary>
[CreateAssetMenu(fileName = "Biome1_RuleTile", menuName = "CatPlatformer/Tiles/Biome Auto Rule Tile")]
public class BiomeAutoRuleTile : RuleTile
{
    [Header("Łączenie z innymi kafelkami na tej samej Tilemapie")]
    [Tooltip("Gdy true, RuleTile łączy się płynnie ze wszystkimi solidnymi kafelkami na tej samej Tilemapie (również ze starszymi statycznymi kafelkami Biome1_r*_c*).")]
    public bool mergeWithAnyTile = true;

    public override bool RuleMatch(int neighbor, TileBase tile)
    {
        if (mergeWithAnyTile)
        {
            switch (neighbor)
            {
                case TilingRuleOutput.Neighbor.This:
                    return tile != null;
                case TilingRuleOutput.Neighbor.NotThis:
                    return tile == null;
            }
        }

        return base.RuleMatch(neighbor, tile);
    }
}
