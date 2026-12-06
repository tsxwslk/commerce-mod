using System;
using System.Collections.Generic;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using xTile;
using xTile.Dimensions;
using xTile.Layers;
using xTile.ObjectModel;
using xTile.Tiles;

namespace CommerceMod;

internal static class RestaurantInterior
{
    private const string DeluxeMap = "Maps/CommerceModDeluxeRestaurant";

    internal static void Register(IModHelper helper)
    {
        helper.Events.Content.AssetRequested += (_, e) =>
        {
            if (e.NameWithoutLocale.IsEquivalentTo(DeluxeMap))
                e.LoadFrom(() => Expand(helper.GameContent.Load<Map>("Maps/Shed2")), AssetLoadPriority.Medium);
        };
    }

    private static Map Expand(Map template)
    {
        var map = new Map();
        var sheets = new Dictionary<TileSheet, TileSheet>();
        foreach (TileSheet source in template.TileSheets)
        {
            var sheet = new TileSheet(source.Id, map, source.ImageSource, source.SheetSize, source.TileSize)
            {
                Margin = source.Margin,
                Spacing = source.Spacing
            };
            CopyProperties(source.Properties, sheet.Properties);
            map.AddTileSheet(sheet);
            sheets.Add(source, sheet);
        }

        CopyProperties(template.Properties, map.Properties);
        foreach (Layer source in template.Layers)
        {
            int width = source.LayerWidth * 2;
            int height = source.LayerHeight * 2;
            var layer = new Layer(source.Id, map, new Size(width, height), source.TileSize);
            CopyProperties(source.Properties, layer.Properties);
            map.AddLayer(layer);

            int exit = width / 2;
            int templateExit = source.LayerWidth / 2;
            bool isBack = source.Id == "Back";
            if (isBack)
                map.Properties["Warp"] = $"{exit} {height} Farm 0 0";

            StaticTile CopyFrame(Tile frame) => new(layer, sheets[frame.TileSheet], frame.BlendMode, frame.TileIndex);
            for (int y = 0; y < height; y++)
            {
                bool southWall = y >= height - 2 && !isBack;
                int sourceY = southWall ? y - source.LayerHeight : y < 4 ? y : 4 + y % 2;
                for (int x = 0; x < width; x++)
                {
                    // Keep the corners and doorway, and repeat the two-tile motif between the walls.
                    int sourceX = x switch
                    {
                        0 or 1 => x,
                        _ when x == width - 1 || (southWall && x == width - 2) => x - source.LayerWidth,
                        _ when southWall && Math.Abs(x - exit) <= 1 => templateExit + x - exit,
                        _ => 2 + x % 2
                    };
                    if (source.Tiles[sourceX, sourceY] is not Tile tile)
                        continue;

                    Tile copy = tile is AnimatedTile animation
                        ? new AnimatedTile(layer, Array.ConvertAll(animation.TileFrames, CopyFrame), animation.FrameInterval)
                        : CopyFrame(tile);
                    CopyProperties(tile.Properties, copy.Properties);
                    layer.Tiles[x, y] = copy;
                }
            }
        }
        return map;
    }

    private static void CopyProperties(IPropertyCollection source, IPropertyCollection target)
    {
        foreach (var pair in source)
            target[pair.Key] = pair.Value;
    }
}
