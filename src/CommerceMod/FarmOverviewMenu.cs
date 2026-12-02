using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StardewValley;
using StardewValley.BellsAndWhistles;
using StardewValley.Menus;
using xTile.Dimensions;
using xTile.Layers;
using Rectangle = Microsoft.Xna.Framework.Rectangle;
using TileRectangle = xTile.Dimensions.Rectangle;

namespace CommerceMod;

internal sealed class FarmOverviewMenu : IClickableMenu, IDisposable
{
    private const float CaptureScale = 0.125f;
    private const int Border = 20;
    private const int HeaderHeight = 64;

    private readonly Texture2D map;
    private readonly Vector2 playerPosition;
    private readonly string title;
    private Rectangle mapBounds;
    private float zoom = 1f;
    private Vector2 mapOrigin;
    private Point? dragPosition;

    private FarmOverviewMenu(Texture2D map, Vector2 playerPosition, string title)
    {
        this.map = map;
        this.playerPosition = playerPosition;
        this.title = title;
        Reposition();
        initializeUpperRightCloseButton();
        Game1.mouseCursorTransparency = 1f;
    }

    internal static FarmOverviewMenu Capture(string title)
    {
        GameLocation farm = Game1.currentLocation;
        var mapArea = new TileRectangle(0, 0, farm.Map.DisplayWidth, farm.Map.DisplayHeight);
        Vector2 position = Game1.player.getStandingPosition();
        var playerPosition = new Vector2(position.X / mapArea.Width, position.Y / mapArea.Height);
        GraphicsDevice device = Game1.graphics.GraphicsDevice;
        // Keep the preview within texture limits even if the map is expanded again.
        float scale = Math.Min(CaptureScale, 2048f / Math.Max(mapArea.Width, mapArea.Height));
        var texture = new RenderTarget2D(device, (int)Math.Ceiling(mapArea.Width * scale), (int)Math.Ceiling(mapArea.Height * scale));
        try
        {
            DrawFarm(farm, mapArea, texture, scale);
            return new FarmOverviewMenu(texture, playerPosition, title);
        }
        catch
        {
            texture.Dispose();
            throw;
        }
    }

    private static void DrawFarm(GameLocation farm, TileRectangle mapArea, RenderTarget2D target, float scale)
    {
        GraphicsDevice device = target.GraphicsDevice;
        RenderTargetBinding[] previousTargets = device.GetRenderTargets();
        Viewport previousGraphicsViewport = device.Viewport;
        Rectangle previousScissor = device.ScissorRectangle;
        TileRectangle previousViewport = Game1.viewport;
        using var batch = new SpriteBatch(device);
        Matrix transform = Matrix.CreateScale(scale, scale, 1f);

        void DrawLayers(List<KeyValuePair<Layer, int>> layers, float depth = -1f)
        {
            float depthStep = layers.Count > 1 ? 0.1f / (layers.Count - 1) : 0f;
            for (int i = 0; i < layers.Count; i++)
                layers[i].Key.Draw(Game1.mapDisplayDevice, mapArea, Location.Origin, wrapAround: false, Game1.pixelZoom, depth + i * depthStep);
        }

        try
        {
            Game1.viewport = mapArea;
            device.SetRenderTarget(target);
            device.Clear(Color.Black);
            Game1.mapDisplayDevice.BeginScene(batch);

            batch.Begin(samplerState: SamplerState.PointClamp, transformMatrix: transform);
            DrawLayers(farm.backgroundLayers);
            farm.drawWater(batch);
            DrawLayers(farm.buildingLayers);
            batch.End();

            batch.Begin(SpriteSortMode.FrontToBack, samplerState: SamplerState.PointClamp, transformMatrix: transform);
            farm.drawFloorDecorations(batch);
            farm.draw(batch);
            DrawLayers(farm.frontLayers, Game1.tileSize);
            farm.drawAboveFrontLayer(batch);
            batch.End();

            batch.Begin(samplerState: SamplerState.PointClamp, transformMatrix: transform);
            DrawLayers(farm.alwaysFrontLayers);
            batch.End();
        }
        finally
        {
            Game1.mapDisplayDevice.EndScene();
            Game1.mapDisplayDevice.BeginScene(Game1.spriteBatch);
            Game1.viewport = previousViewport;
            device.SetRenderTargets(previousTargets);
            device.Viewport = previousGraphicsViewport;
            device.ScissorRectangle = previousScissor;
        }
    }

    public override void draw(SpriteBatch b)
    {
        Reposition();
        upperRightCloseButton.bounds = new Rectangle(xPositionOnScreen + width - 48, yPositionOnScreen + 8, 48, 48);

        b.Draw(Game1.staminaRect, new Rectangle(0, 0, Game1.uiViewport.Width, Game1.uiViewport.Height), Color.Black * 0.7f);
        drawTextureBox(b, xPositionOnScreen, yPositionOnScreen, width, height, Color.White);
        SpriteText.drawStringHorizontallyCenteredAt(b, title, xPositionOnScreen + width / 2, yPositionOnScreen + 18);
        var source = new Rectangle((int)mapOrigin.X, (int)mapOrigin.Y, (int)(map.Width / zoom), (int)(map.Height / zoom));
        b.Draw(map, mapBounds, source, Color.White);

        var playerPixel = new Point((int)(playerPosition.X * map.Width), (int)(playerPosition.Y * map.Height));
        if (source.Contains(playerPixel))
        {
            int markerX = mapBounds.X + (playerPixel.X - source.X) * mapBounds.Width / source.Width;
            int markerY = mapBounds.Y + (playerPixel.Y - source.Y) * mapBounds.Height / source.Height;
            b.Draw(Game1.staminaRect, Rectangle.Intersect(mapBounds, new Rectangle(markerX - 5, markerY - 5, 11, 11)), Color.Black);
            b.Draw(Game1.staminaRect, Rectangle.Intersect(mapBounds, new Rectangle(markerX - 3, markerY - 3, 7, 7)), Color.Gold);
        }

        upperRightCloseButton.draw(b);
        drawMouse(b);
    }

    public override void receiveScrollWheelAction(int direction) => ZoomAt(Game1.getMousePosition(ui_scale: true), direction);

    public override void receiveLeftClick(int x, int y, bool playSound = true)
    {
        if (mapBounds.Contains(x, y))
            dragPosition = new Point(x, y);
        else
            base.receiveLeftClick(x, y, playSound);
    }

    public override void leftClickHeld(int x, int y)
    {
        if (dragPosition is not Point previous)
            return;

        var delta = new Vector2(
            (previous.X - x) * (float)map.Width / mapBounds.Width,
            (previous.Y - y) * (float)map.Height / mapBounds.Height);
        SetMapOrigin(mapOrigin + delta / zoom);
        dragPosition = new Point(x, y);
    }

    public override void releaseLeftClick(int x, int y) => dragPosition = null;

    public override void receiveKeyPress(Keys key)
    {
        if (key == Keys.Escape)
            exitThisMenu();
        else
            base.receiveKeyPress(key);
    }

    public override void gameWindowSizeChanged(Rectangle oldBounds, Rectangle newBounds) => Reposition();

    public void Dispose() => map.Dispose();

    private void ZoomAt(Point cursor, int direction)
    {
        if (!mapBounds.Contains(cursor))
            return;

        float nextZoom = MathHelper.Clamp(zoom + 0.5f * Math.Sign(direction), 1f, 4f);
        var offset = new Vector2(
            (cursor.X - mapBounds.X) * (float)map.Width / mapBounds.Width,
            (cursor.Y - mapBounds.Y) * (float)map.Height / mapBounds.Height);
        Vector2 origin = mapOrigin + offset * (1f / zoom - 1f / nextZoom);
        zoom = nextZoom;
        SetMapOrigin(origin);
    }

    private void SetMapOrigin(Vector2 origin)
    {
        var limit = new Vector2(map.Width, map.Height) * (1f - 1f / zoom);
        mapOrigin = Vector2.Clamp(origin, Vector2.Zero, limit);
    }

    private void Reposition()
    {
        int viewportWidth = Game1.uiViewport.Width;
        int viewportHeight = Game1.uiViewport.Height;
        float scale = Math.Min((viewportWidth - 4f * Border) / map.Width, (viewportHeight - HeaderHeight - 3f * Border) / map.Height);
        int mapWidth = Math.Max(1, (int)(map.Width * scale));
        int mapHeight = Math.Max(1, (int)(map.Height * scale));
        width = Math.Max(256, mapWidth + 2 * Border);
        height = mapHeight + HeaderHeight + Border;
        xPositionOnScreen = (viewportWidth - width) / 2;
        yPositionOnScreen = (viewportHeight - height) / 2;
        mapBounds = new Rectangle((viewportWidth - mapWidth) / 2, yPositionOnScreen + HeaderHeight, mapWidth, mapHeight);
    }
}
