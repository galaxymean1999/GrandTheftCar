// =====================================================================================
//  GTA-1 STYLE TOP-DOWN ACTION GAME  -  single file, zero external assets
//  Target: MonoGame 3.8.x  (DesktopGL or WindowsDX template)
//
//  SETUP: Replace the template's Game1.cs with this file. The namespace below is
//  "GtaClone". Your template's Program.cs must reference it, e.g.
//        using var game = new GtaClone.Game1();
//        game.Run();
//  (or simply rename the namespace below to match your project's root namespace).
// =====================================================================================
using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace GtaClone {
	// ------------------------------------------------------------------ enums
	public enum TileType : byte { Road, Sidewalk, Grass, Building }
	public enum CarStyle { Sedan, Sports, Taxi, Van, Police }
	public enum PedState { Walk, Flee, Attack }
	public enum GamePhase { Playing, Wasted }
	public enum PlayerMode { OnFoot, Entering, InCar, Exiting }

	// ------------------------------------------------------------------ data classes
	public class Car {
		public Vector2 Pos, Vel;
		public float Angle, Spin, Steer;
		public CarStyle Style;
		public Texture2D Tex;
		public float MaxSpeed = 360f, Accel = 260f, BrakePower = 560f, TurnRate = 2.6f, Grip = 6f, Mass = 1f;
		public float Health = 100f, MaxHealth = 100f;
		public bool IsPlayerDriven, HasDriver, IsPolice, Wrecked, HitByPlayer, Remove;
		public float WreckTimer, HitCooldown, FxTimer, PanicTimer, SkidTimer;
		public float InThrottle, InSteer;
		public bool InHandbrake;
		// civilian AI
		public List<Vector2> Route = new List<Vector2>();
		public int NodeI, NodeJ, HeadDir, PendingOut, StuckCount;
		public float Cruise = 170f, BlockedTimer, IgnoreTimer, StuckTimer, ReverseTimer;
		// police AI
		public List<Point> Path = new List<Point>();
		public float PathTimer, OfficerTimer;
		public int OfficersLeft = 2;

		public Vector2 Fwd { get { return new Vector2((float)Math.Cos(Angle), (float)Math.Sin(Angle)); } }
		public Vector2 Right { get { return new Vector2(-(float)Math.Sin(Angle), (float)Math.Cos(Angle)); } }
		public float ForwardSpeed { get { return Vector2.Dot(Vel, Fwd); } }
		public float EffMass { get { return Wrecked ? Mass * 2.5f : Mass; } }
		public Vector2 CirclePos(int k) { return Pos + Fwd * (k * 14f); }
	}

	public class Ped {
		public Vector2 Pos, FleeFrom, TargetPos;
		public float Angle, Health = 10f, Phase, FleeTimer, ShootTimer, MuzzleTimer, WalkSpeed = 60f, PathTimer;
		public PedState State = PedState.Walk;
		public bool IsCop, Dead;
		public int Variant, Dir;
		public Point TargetTile;
		public List<Point> Path = new List<Point>();
	}

	public class Player {
		public Vector2 Pos;
		public float Angle, Health = 100f, FireCd, MuzzleTimer, Phase, RamCooldown;
		public PlayerMode Mode = PlayerMode.OnFoot;
	}

	public class Bullet { public Vector2 Pos, Prev, Vel; public float Life, Damage; public bool FromPlayer, Dead; }
	public class Particle { public Vector2 Pos, Vel; public float Life, MaxLife, S0, S1, Drag; public Color C0, C1; public bool Additive; }
	public class Decal { public Texture2D Tex; public Vector2 Pos; public float Angle, Scale, Age; public Color Tint; }
	public class Pickup { public Vector2 Pos; public bool Active = true; public float Timer; }
	public class FloatText { public Vector2 Pos; public string Text; public float Life; public Color Color; }
	public struct Skid { public Vector2 Pos; public float Angle, Alpha; }

	// ------------------------------------------------------------------ procedural drawing helpers
	public static class Gfx {
		public static int Hash(int x, int y, int seed) {
			unchecked {
				uint h = (uint)(x * 374761393 + y * 668265263 + seed * 362437);
				h = (h ^ (h >> 13)) * 1274126177u;
				h ^= h >> 16;
				return (int)(h & 0x7fffffff);
			}
		}

		public static Color Mul(Color c, float f) {
			return new Color((int)(c.R * f), (int)(c.G * f), (int)(c.B * f), 255);
		}

		public static Color Premul(Color c) {
			return new Color(c.R * c.A / 255, c.G * c.A / 255, c.B * c.A / 255, (int)c.A);
		}

		public static void Rect(Color[] p, int w, int h, int x, int y, int rw, int rh, Color c) {
			int y0 = Math.Max(0, y), y1 = Math.Min(h, y + rh), x0 = Math.Max(0, x), x1 = Math.Min(w, x + rw);
			for (int yy = y0; yy < y1; yy++)
				for (int xx = x0; xx < x1; xx++) p[yy * w + xx] = c;
		}

		public static void Ellipse(Color[] p, int w, int h, float cx, float cy, float rx, float ry, Color c) {
			int x0 = Math.Max(0, (int)Math.Floor(cx - rx)), x1 = Math.Min(w - 1, (int)Math.Ceiling(cx + rx));
			int y0 = Math.Max(0, (int)Math.Floor(cy - ry)), y1 = Math.Min(h - 1, (int)Math.Ceiling(cy + ry));
			for (int y = y0; y <= y1; y++)
				for (int x = x0; x <= x1; x++) {
					float dx = (x + 0.5f - cx) / rx, dy = (y + 0.5f - cy) / ry;
					if (dx * dx + dy * dy <= 1f) p[y * w + x] = c;
				}
		}

		public static void RoundRect(Color[] p, int w, int h, int x, int y, int rw, int rh, float r, Color c) {
			int y0 = Math.Max(0, y), y1 = Math.Min(h, y + rh), x0 = Math.Max(0, x), x1 = Math.Min(w, x + rw);
			for (int yy = y0; yy < y1; yy++)
				for (int xx = x0; xx < x1; xx++) {
					float nx = MathHelper.Clamp(xx + 0.5f, x + r, x + rw - r);
					float ny = MathHelper.Clamp(yy + 0.5f, y + r, y + rh - r);
					float dx = xx + 0.5f - nx, dy = yy + 0.5f - ny;
					if (dx * dx + dy * dy <= r * r) p[yy * w + xx] = c;
				}
		}

		public static void Poly(Color[] p, int w, int h, Vector2[] pts, Color c) {
			for (int y = 0; y < h; y++)
				for (int x = 0; x < w; x++) {
					float px = x + 0.5f, py = y + 0.5f;
					bool inside = false;
					for (int i = 0, j = pts.Length - 1; i < pts.Length; j = i++) {
						if (((pts[i].Y > py) != (pts[j].Y > py)) &&
							(px < (pts[j].X - pts[i].X) * (py - pts[i].Y) / (pts[j].Y - pts[i].Y) + pts[i].X))
							inside = !inside;
					}
					if (inside) p[y * w + x] = c;
				}
		}

		// Converts straight-alpha pixels to premultiplied alpha (what SpriteBatch expects) and uploads.
		public static Texture2D Make(GraphicsDevice gd, int w, int h, Color[] p) {
			for (int i = 0; i < p.Length; i++) {
				Color c = p[i];
				if (c.A == 255) continue;
				if (c.A == 0) { p[i] = Color.Transparent; continue; }
				p[i] = Premul(c);
			}
			Texture2D t = new Texture2D(gd, w, h);
			t.SetData(p);
			return t;
		}
	}

	// ================================================================== GAME
	public class Game1 : Game {
		// ---------------------------------------------------------- constants
		const int TileSize = 64, MapW = 40, MapH = 40;
		const int WorldW = MapW * TileSize, WorldH = MapH * TileSize;
		const int ChunkPx = 640, ChunksX = WorldW / ChunkPx, ChunksY = WorldH / ChunkPx;
		const string FontChars = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789$:.-!/%+>";

		static readonly int[] DI = { 1, 0, -1, 0 };
		static readonly int[] DJ = { 0, 1, 0, -1 };
		static readonly Vector2[] Dirs = { new Vector2(1, 0), new Vector2(0, 1), new Vector2(-1, 0), new Vector2(0, -1) };

		static readonly Color[] RoofPalette =
		{
			new Color(112, 114, 124), new Color(150, 92, 74), new Color(92, 112, 140),
			new Color(142, 132, 102), new Color(84, 100, 88), new Color(164, 154, 146)
		};

		static readonly string[] FontData =
		{
			".XXX.|X...X|X...X|XXXXX|X...X|X...X|X...X", // A
            "XXXX.|X...X|X...X|XXXX.|X...X|X...X|XXXX.", // B
            ".XXX.|X...X|X....|X....|X....|X...X|.XXX.", // C
            "XXXX.|X...X|X...X|X...X|X...X|X...X|XXXX.", // D
            "XXXXX|X....|X....|XXXX.|X....|X....|XXXXX", // E
            "XXXXX|X....|X....|XXXX.|X....|X....|X....", // F
            ".XXX.|X...X|X....|X.XXX|X...X|X...X|.XXXX", // G
            "X...X|X...X|X...X|XXXXX|X...X|X...X|X...X", // H
            ".XXX.|..X..|..X..|..X..|..X..|..X..|.XXX.", // I
            "..XXX|...X.|...X.|...X.|...X.|X..X.|.XX..", // J
            "X...X|X..X.|X.X..|XX...|X.X..|X..X.|X...X", // K
            "X....|X....|X....|X....|X....|X....|XXXXX", // L
            "X...X|XX.XX|X.X.X|X.X.X|X...X|X...X|X...X", // M
            "X...X|XX..X|X.X.X|X..XX|X...X|X...X|X...X", // N
            ".XXX.|X...X|X...X|X...X|X...X|X...X|.XXX.", // O
            "XXXX.|X...X|X...X|XXXX.|X....|X....|X....", // P
            ".XXX.|X...X|X...X|X...X|X.X.X|X..X.|.XX.X", // Q
            "XXXX.|X...X|X...X|XXXX.|X.X..|X..X.|X...X", // R
            ".XXXX|X....|X....|.XXX.|....X|....X|XXXX.", // S
            "XXXXX|..X..|..X..|..X..|..X..|..X..|..X..", // T
            "X...X|X...X|X...X|X...X|X...X|X...X|.XXX.", // U
            "X...X|X...X|X...X|X...X|X...X|.X.X.|..X..", // V
            "X...X|X...X|X...X|X.X.X|X.X.X|XX.XX|X...X", // W
            "X...X|X...X|.X.X.|..X..|.X.X.|X...X|X...X", // X
            "X...X|X...X|.X.X.|..X..|..X..|..X..|..X..", // Y
            "XXXXX|....X|...X.|..X..|.X...|X....|XXXXX", // Z
            ".XXX.|X...X|X..XX|X.X.X|XX..X|X...X|.XXX.", // 0
            "..X..|.XX..|..X..|..X..|..X..|..X..|.XXX.", // 1
            ".XXX.|X...X|....X|...X.|..X..|.X...|XXXXX", // 2
            "XXXX.|....X|....X|.XXX.|....X|....X|XXXX.", // 3
            "...X.|..XX.|.X.X.|X..X.|XXXXX|...X.|...X.", // 4
            "XXXXX|X....|XXXX.|....X|....X|X...X|.XXX.", // 5
            "..XX.|.X...|X....|XXXX.|X...X|X...X|.XXX.", // 6
            "XXXXX|....X|...X.|..X..|.X...|.X...|.X...", // 7
            ".XXX.|X...X|X...X|.XXX.|X...X|X...X|.XXX.", // 8
            ".XXX.|X...X|X...X|.XXXX|....X|...X.|.XX..", // 9
            "..X..|.XXXX|X.X..|.XXX.|..X.X|XXXX.|..X..", // $
            ".....|..X..|..X..|.....|..X..|..X..|.....", // :
            ".....|.....|.....|.....|.....|.XX..|.XX..", // .
            ".....|.....|.....|XXXXX|.....|.....|.....", // -
            "..X..|..X..|..X..|..X..|..X..|.....|..X..", // !
            "....X|....X|...X.|..X..|.X...|X....|X....", // /
            "XX..X|XX..X|...X.|..X..|.X...|X..XX|X..XX", // %
            ".....|..X..|..X..|XXXXX|..X..|..X..|.....", // +
            "X....|.X...|..X..|...X.|..X..|.X...|X....", // >
        };

		// ---------------------------------------------------------- core fields
		GraphicsDeviceManager graphics;
		SpriteBatch sb;
		Random rng = new Random();
		BlendState additive;

		TileType[,] tiles = new TileType[MapW, MapH];
		List<Rectangle> buildingRects = new List<Rectangle>();
		List<int> buildingPal = new List<int>();
		List<Point> walkSpawnTiles = new List<Point>();

		Texture2D pixel, soft, fontTex, starTex, pickupTex, muzzleTex, miniTex;
		Texture2D[] chunkTex, bloodTex, sedanTex, sportsTex, vanTex;
		Texture2D taxiTex, policeTex;
		Texture2D[][] pedTex;

		KeyboardState ks, pks;
		MouseState ms, pms;

		float time;
		GamePhase phase;
		Player player;
		Car playerCar;

		List<Car> cars = new List<Car>();
		List<Ped> peds = new List<Ped>();
		List<Bullet> bullets = new List<Bullet>();
		List<Particle> particles = new List<Particle>();
		List<Decal> decals = new List<Decal>();
		List<Pickup> pickups = new List<Pickup>();
		List<FloatText> floatTexts = new List<FloatText>();
		Skid[] skids = new Skid[420];
		int skidHead;

		int cash;
		float wanted, evadeTimer, starFlash, shake, hurtFlash, deathTimer, mouseAimTimer, spawnTimer, helpTimer;

		Vector2 camPos, viewMin, viewMax, exitFrom, exitTo;
		float zoom = 1.2f, transTimer;
		Matrix camMatrix = Matrix.Identity;

		int[] bfsPrev = new int[MapW * MapH];
		int[] bfsQueue = new int[MapW * MapH];

		// =================================================================== setup
		public Game1() {
			graphics = new GraphicsDeviceManager(this);
			graphics.PreferredBackBufferWidth = 1280;
			graphics.PreferredBackBufferHeight = 720;
			Content.RootDirectory = "Content";
			IsMouseVisible = true;
			Window.Title = "GRAND THEFT AUTO - TOP DOWN";
		}

		protected override void Initialize() {
			base.Initialize();
		}

		protected override void LoadContent() {
			sb = new SpriteBatch(GraphicsDevice);
			additive = new BlendState {
				ColorSourceBlend = Blend.One,
				AlphaSourceBlend = Blend.One,
				ColorDestinationBlend = Blend.One,
				AlphaDestinationBlend = Blend.One
			};
			pixel = new Texture2D(GraphicsDevice, 1, 1);
			pixel.SetData(new Color[] { Color.White });

			BuildSoftTexture();
			BuildFont();
			BuildIcons();
			BuildCarTextures();
			BuildPedTextures();
			BuildBloodTextures();
			GenerateMap();
			BuildMapTextures();
			ResetGame();
		}

		// ------------------------------------------------------------ small helpers
		float Rf(float a, float b) { return a + (float)rng.NextDouble() * (b - a); }
		Vector2 RandOffset(float r) { return new Vector2(Rf(-r, r), Rf(-r, r)); }
		static float AngleOf(Vector2 v) { return (float)Math.Atan2(v.Y, v.X); }
		static float Cross(Vector2 a, Vector2 b) { return a.X * b.Y - a.Y * b.X; }
		static float RotateToward(float cur, float target, float maxStep) {
			float d = MathHelper.WrapAngle(target - cur);
			if (Math.Abs(d) <= maxStep) return cur + d;
			return cur + Math.Sign(d) * maxStep;
		}
		static bool IsRoadIdx(int i) { int m = ((i % 10) + 10) % 10; return m == 4 || m == 5; }
		static Point TileOf(Vector2 p) {
			return new Point(MathHelper.Clamp((int)Math.Floor(p.X / TileSize), 0, MapW - 1),
							 MathHelper.Clamp((int)Math.Floor(p.Y / TileSize), 0, MapH - 1));
		}
		static Vector2 TileCenter(Point t) { return new Vector2(t.X * TileSize + TileSize / 2, t.Y * TileSize + TileSize / 2); }
		static Vector2 NodeCenter(int i, int j) { return new Vector2((5 + 10 * i) * TileSize, (5 + 10 * j) * TileSize); }
		static bool NodeValid(int i, int j) { return i >= 0 && j >= 0 && i < 4 && j < 4; }
		static Vector2 LaneEntry(int i, int j, int d) { return NodeCenter(i, j) - Dirs[d] * 64f + Dirs[(d + 1) % 4] * 32f; }
		static Vector2 LaneExit(int i, int j, int d) { return NodeCenter(i, j) + Dirs[d] * 64f + Dirs[(d + 1) % 4] * 32f; }
		bool Down(Keys k) { return ks.IsKeyDown(k); }
		bool Pressed(Keys k) { return ks.IsKeyDown(k) && pks.IsKeyUp(k); }
		bool InView(Vector2 p, float m) {
			return p.X > viewMin.X - m && p.X < viewMax.X + m && p.Y > viewMin.Y - m && p.Y < viewMax.Y + m;
		}

		// =================================================================== procedural textures
		void BuildSoftTexture() {
			int s = 32;
			Color[] p = new Color[s * s];
			for (int y = 0; y < s; y++)
				for (int x = 0; x < s; x++) {
					float dx = x + 0.5f - 16f, dy = y + 0.5f - 16f;
					float d = (float)Math.Sqrt(dx * dx + dy * dy) / 16f;
					float a = d >= 1f ? 0f : (float)Math.Pow(1f - d, 1.6);
					p[y * s + x] = new Color(255, 255, 255, (int)(a * 255f));
				}
			soft = Gfx.Make(GraphicsDevice, s, s, p);
		}

		void BuildFont() {
			int n = FontData.Length, w = n * 6;
			Color[] p = new Color[w * 8];
			for (int g = 0; g < n; g++) {
				string[] rows = FontData[g].Split('|');
				for (int r = 0; r < 7 && r < rows.Length; r++)
					for (int c = 0; c < 5 && c < rows[r].Length; c++)
						if (rows[r][c] == 'X') p[r * w + g * 6 + c] = Color.White;
			}
			fontTex = Gfx.Make(GraphicsDevice, w, 8, p);
		}

		void BuildIcons() {
			// 5-point star
			Color[] sp = new Color[16 * 16];
			Vector2[] pts = new Vector2[10];
			for (int i = 0; i < 10; i++) {
				float a = -MathHelper.PiOver2 + i * MathHelper.Pi / 5f;
				float r = (i % 2 == 0) ? 7.7f : 3.2f;
				pts[i] = new Vector2(8f + r * (float)Math.Cos(a), 8.4f + r * (float)Math.Sin(a));
			}
			Gfx.Poly(sp, 16, 16, pts, Color.White);
			starTex = Gfx.Make(GraphicsDevice, 16, 16, sp);

			// health pickup (red cross on white tile)
			Color[] pp = new Color[16 * 16];
			Gfx.RoundRect(pp, 16, 16, 0, 0, 16, 16, 3f, new Color(235, 235, 235));
			Gfx.RoundRect(pp, 16, 16, 1, 1, 14, 14, 2.5f, new Color(250, 250, 250));
			Gfx.Rect(pp, 16, 16, 6, 3, 4, 10, new Color(210, 30, 30));
			Gfx.Rect(pp, 16, 16, 3, 6, 10, 4, new Color(210, 30, 30));
			pickupTex = Gfx.Make(GraphicsDevice, 16, 16, pp);

			// muzzle flash
			Color[] mp = new Color[24 * 24];
			Vector2[] mpts = new Vector2[16];
			for (int i = 0; i < 16; i++) {
				float a = i * MathHelper.Pi / 8f;
				float r = (i % 2 == 0) ? 11.5f : 3.6f;
				mpts[i] = new Vector2(12f + r * (float)Math.Cos(a), 12f + r * (float)Math.Sin(a));
			}
			Gfx.Poly(mp, 24, 24, mpts, new Color(255, 215, 80));
			Gfx.Ellipse(mp, 24, 24, 12f, 12f, 4f, 4f, new Color(255, 255, 235));
			muzzleTex = Gfx.Make(GraphicsDevice, 24, 24, mp);
		}

		void BuildCarTextures() {
			Color[] sedanCols =
			{
				new Color(40, 90, 170), new Color(30, 110, 70), new Color(120, 125, 130),
				new Color(150, 35, 45), new Color(200, 190, 160), new Color(35, 120, 130)
			};
			Color[] sportsCols =
			{
				new Color(210, 35, 35), new Color(240, 200, 30), new Color(230, 120, 20), new Color(150, 40, 200)
			};
			Color[] vanCols = { new Color(230, 230, 230), new Color(90, 120, 160), new Color(160, 100, 50) };

			sedanTex = new Texture2D[sedanCols.Length];
			for (int i = 0; i < sedanCols.Length; i++) sedanTex[i] = MakeCarTexture(sedanCols[i], CarStyle.Sedan);
			sportsTex = new Texture2D[sportsCols.Length];
			for (int i = 0; i < sportsCols.Length; i++) sportsTex[i] = MakeCarTexture(sportsCols[i], CarStyle.Sports);
			vanTex = new Texture2D[vanCols.Length];
			for (int i = 0; i < vanCols.Length; i++) vanTex[i] = MakeCarTexture(vanCols[i], CarStyle.Van);
			taxiTex = MakeCarTexture(new Color(240, 200, 30), CarStyle.Taxi);
			policeTex = MakeCarTexture(new Color(24, 24, 32), CarStyle.Police);
		}

		Texture2D MakeCarTexture(Color body, CarStyle style) {
			const int W = 56, H = 28;
			Color[] p = new Color[W * H];
			Color dark = Gfx.Mul(body, 0.55f), light = Gfx.Mul(body, 1.18f);
			Color glass = new Color(38, 58, 84), tire = new Color(22, 22, 24);

			int bx = style == CarStyle.Van ? 0 : 1, bw = style == CarStyle.Van ? 56 : 54;
			foreach (int wx in new int[] { 8, 40 }) {
				Gfx.Rect(p, W, H, wx, 0, 10, 4, tire);
				Gfx.Rect(p, W, H, wx, 24, 10, 4, tire);
			}
			Gfx.RoundRect(p, W, H, bx, 2, bw, 24, 6f, dark);
			Gfx.RoundRect(p, W, H, bx + 1, 3, bw - 2, 22, 5f, body);
			Gfx.Rect(p, W, H, bx + 3, 24, bw - 6, 1, dark);

			switch (style) {
				case CarStyle.Sedan:
				case CarStyle.Taxi:
					Gfx.Rect(p, W, H, 20, 5, 14, 18, light);
					Gfx.Rect(p, W, H, 34, 5, 5, 18, glass);
					Gfx.Rect(p, W, H, 15, 5, 5, 18, glass);
					if (style == CarStyle.Taxi) {
						Gfx.Rect(p, W, H, 23, 10, 8, 8, Color.Black);
						Gfx.Rect(p, W, H, 24, 11, 6, 6, new Color(255, 255, 190));
						for (int x = 10, i = 0; x < 46; x += 4, i++) {
							Color cc = (i % 2 == 0) ? Color.Black : Color.White;
							Gfx.Rect(p, W, H, x, 3, 2, 2, cc);
							Gfx.Rect(p, W, H, x, 23, 2, 2, cc);
						}
					}
					break;
				case CarStyle.Sports:
					Gfx.Rect(p, W, H, 22, 6, 9, 16, light);
					Gfx.Rect(p, W, H, 3, 11, 50, 2, new Color(240, 240, 240));
					Gfx.Rect(p, W, H, 3, 15, 50, 2, new Color(240, 240, 240));
					Gfx.Rect(p, W, H, 31, 5, 5, 18, glass);
					Gfx.Rect(p, W, H, 17, 6, 5, 16, glass);
					Gfx.Rect(p, W, H, 1, 5, 3, 18, dark);
					break;
				case CarStyle.Van:
					Gfx.Rect(p, W, H, 4, 5, 36, 18, Gfx.Mul(body, 1.1f));
					for (int x = 9; x < 38; x += 7) Gfx.Rect(p, W, H, x, 5, 1, 18, dark);
					Gfx.Rect(p, W, H, 40, 5, 5, 18, glass);
					break;
				case CarStyle.Police:
					Gfx.Rect(p, W, H, 12, 4, 28, 20, new Color(235, 235, 240));
					Gfx.Rect(p, W, H, 20, 5, 14, 18, new Color(30, 30, 38));
					Gfx.Rect(p, W, H, 34, 5, 5, 18, glass);
					Gfx.Rect(p, W, H, 15, 5, 5, 18, glass);
					Gfx.Rect(p, W, H, 25, 7, 4, 6, new Color(255, 50, 50));
					Gfx.Rect(p, W, H, 25, 15, 4, 6, new Color(60, 100, 255));
					break;
			}
			// lights
			Gfx.Rect(p, W, H, bx + bw - 3, 4, 2, 5, new Color(255, 240, 170));
			Gfx.Rect(p, W, H, bx + bw - 3, 19, 2, 5, new Color(255, 240, 170));
			Gfx.Rect(p, W, H, bx + 1, 4, 2, 5, new Color(225, 30, 30));
			Gfx.Rect(p, W, H, bx + 1, 19, 2, 5, new Color(225, 30, 30));
			return Gfx.Make(GraphicsDevice, W, H, p);
		}

		void BuildPedTextures() {
			Color[] shirts =
			{
				new Color(200, 60, 60), new Color(60, 120, 200), new Color(80, 170, 90), new Color(220, 190, 60),
				new Color(150, 80, 180), new Color(230, 230, 230), new Color(230, 130, 50), new Color(70, 70, 80)
			};
			Color[] hairs = { new Color(30, 22, 18), new Color(90, 60, 30), new Color(200, 170, 90), new Color(150, 150, 150), new Color(20, 20, 20) };
			Color[] skins = { new Color(240, 200, 160), new Color(200, 150, 110), new Color(140, 95, 65), new Color(235, 190, 150) };
			pedTex = new Texture2D[10][];
			for (int v = 0; v < 8; v++) {
				pedTex[v] = new Texture2D[2];
				for (int f = 0; f < 2; f++)
					pedTex[v][f] = MakePedTexture(shirts[v], hairs[v % hairs.Length], skins[v % skins.Length], f, false, false);
			}
			pedTex[8] = new Texture2D[2];
			pedTex[9] = new Texture2D[2];
			for (int f = 0; f < 2; f++) {
				pedTex[8][f] = MakePedTexture(new Color(30, 50, 115), new Color(20, 20, 20), skins[0], f, true, true);
				pedTex[9][f] = MakePedTexture(new Color(235, 205, 50), new Color(30, 22, 18), skins[0], f, true, false);
			}
		}

		Texture2D MakePedTexture(Color shirt, Color hair, Color skin, int frame, bool armed, bool cop) {
			const int S = 16;
			Color[] p = new Color[S * S];
			Color shoe = new Color(30, 30, 34);
			float a = frame == 0 ? 1f : -1f;
			Gfx.Ellipse(p, S, S, 8f + 3f * a, 5f, 2.2f, 1.5f, shoe);
			Gfx.Ellipse(p, S, S, 8f - 3f * a, 11f, 2.2f, 1.5f, shoe);
			Color sleeve = Gfx.Mul(shirt, 0.8f);
			if (armed) {
				Gfx.Ellipse(p, S, S, 11f, 11.5f, 3f, 1.4f, sleeve);
				Gfx.Ellipse(p, S, S, 13.5f, 11f, 1.3f, 1.3f, skin);
				Gfx.Rect(p, S, S, 13, 10, 3, 2, new Color(25, 25, 28));
				Gfx.Ellipse(p, S, S, 8f + a, 2.6f, 1.5f, 1.5f, skin);
			}
			else {
				Gfx.Ellipse(p, S, S, 8f + 2f * a, 2.6f, 1.6f, 1.6f, skin);
				Gfx.Ellipse(p, S, S, 8f - 2f * a, 13.4f, 1.6f, 1.6f, skin);
			}
			Gfx.Ellipse(p, S, S, 8f, 8f, 3.2f, 5.6f, shirt);
			Gfx.Ellipse(p, S, S, 8.6f, 8f, 3.1f, 3.1f, skin);
			Gfx.Ellipse(p, S, S, 7.8f, 8f, 2.5f, 3.0f, hair);
			if (cop) {
				Gfx.Ellipse(p, S, S, 8.2f, 8f, 3.4f, 3.4f, new Color(20, 30, 70));
				Gfx.Rect(p, S, S, 10, 7, 3, 2, new Color(10, 10, 14));
			}
			return Gfx.Make(GraphicsDevice, S, S, p);
		}

		void BuildBloodTextures() {
			bloodTex = new Texture2D[3];
			Random br = new Random(99);
			for (int t = 0; t < 3; t++) {
				const int S = 28;
				Color[] p = new Color[S * S];
				for (int i = 0; i < 11; i++) {
					float cx = 14f + (float)(br.NextDouble() - 0.5) * 12f, cy = 14f + (float)(br.NextDouble() - 0.5) * 12f;
					float r = 2.5f + (float)br.NextDouble() * 5f;
					Gfx.Ellipse(p, S, S, cx, cy, r, r * 0.8f, new Color(125, 10, 10, 225));
				}
				for (int i = 0; i < 5; i++) {
					float cx = 14f + (float)(br.NextDouble() - 0.5) * 8f, cy = 14f + (float)(br.NextDouble() - 0.5) * 8f;
					Gfx.Ellipse(p, S, S, cx, cy, 2f, 2f, new Color(85, 0, 0, 235));
				}
				bloodTex[t] = Gfx.Make(GraphicsDevice, S, S, p);
			}
		}

		// =================================================================== MAP GENERATION
		bool IsCrosswalk(int x, int y) {
			if (x < 0 || y < 0 || x >= MapW || y >= MapH) return false;
			if (tiles[x, y] != TileType.Road) return false;
			bool rx = IsRoadIdx(x), ry = IsRoadIdx(y);
			if (rx && ry) return false;
			if (rx) return IsRoadIdx(y - 1) || IsRoadIdx(y + 1);
			return IsRoadIdx(x - 1) || IsRoadIdx(x + 1);
		}

		bool PedWalkable(int x, int y) {
			if (x < 0 || y < 0 || x >= MapW || y >= MapH) return false;
			TileType t = tiles[x, y];
			if (t == TileType.Sidewalk || t == TileType.Grass) return true;
			if (t == TileType.Road) return IsCrosswalk(x, y);
			return false;
		}

		void GenerateMap() {
			Random mr = new Random(1975);
			for (int y = 0; y < MapH; y++)
				for (int x = 0; x < MapW; x++)
					tiles[x, y] = (IsRoadIdx(x) || IsRoadIdx(y)) ? TileType.Road : TileType.Building;

			int[][] rg = { new int[] { 0, 3 }, new int[] { 6, 13 }, new int[] { 16, 23 }, new int[] { 26, 33 }, new int[] { 36, 39 } };
			for (int bi = 0; bi < 5; bi++)
				for (int bj = 0; bj < 5; bj++) {
					int x0 = rg[bi][0], x1 = rg[bi][1], y0 = rg[bj][0], y1 = rg[bj][1];
					bool sl = x0 > 0, sr = x1 < MapW - 1, st = y0 > 0, sbm = y1 < MapH - 1;
					for (int y = y0; y <= y1; y++)
						for (int x = x0; x <= x1; x++)
							if ((sl && x == x0) || (sr && x == x1) || (st && y == y0) || (sbm && y == y1))
								tiles[x, y] = TileType.Sidewalk;
					int ix0 = x0 + (sl ? 1 : 0), ix1 = x1 - (sr ? 1 : 0), iy0 = y0 + (st ? 1 : 0), iy1 = y1 - (sbm ? 1 : 0);
					bool inner = bi >= 1 && bi <= 3 && bj >= 1 && bj <= 3;
					bool park = inner && (((bi + bj * 3) % 4 == 1) || (bi == 1 && bj == 3));
					if (park) {
						for (int y = iy0; y <= iy1; y++)
							for (int x = ix0; x <= ix1; x++) {
								bool path = (x == ix0 + 2 || x == ix0 + 3 || y == iy0 + 2 || y == iy0 + 3);
								tiles[x, y] = path ? TileType.Sidewalk : TileType.Grass;
							}
					}
					else {
						Subdivide(new Rectangle(ix0, iy0, ix1 - ix0 + 1, iy1 - iy0 + 1), 0, mr);
					}
				}

			walkSpawnTiles.Clear();
			for (int y = 0; y < MapH; y++)
				for (int x = 0; x < MapW; x++)
					if (tiles[x, y] == TileType.Sidewalk || tiles[x, y] == TileType.Grass)
						walkSpawnTiles.Add(new Point(x, y));
		}

		void Subdivide(Rectangle r, int depth, Random mr) {
			int w = r.Width, h = r.Height;
			if (depth < 3 && (w >= 4 || h >= 4) && mr.NextDouble() < 0.8) {
				bool splitW = w >= 4 && (h < 4 || w > h || (w == h && mr.Next(2) == 0));
				if (splitW) {
					int cut = 2 + mr.Next(w - 3);
					Subdivide(new Rectangle(r.X, r.Y, cut, h), depth + 1, mr);
					Subdivide(new Rectangle(r.X + cut, r.Y, w - cut, h), depth + 1, mr);
				}
				else {
					int cut = 2 + mr.Next(h - 3);
					Subdivide(new Rectangle(r.X, r.Y, w, cut), depth + 1, mr);
					Subdivide(new Rectangle(r.X, r.Y + cut, w, h - cut), depth + 1, mr);
				}
				return;
			}
			buildingRects.Add(r);
			buildingPal.Add(mr.Next(RoofPalette.Length));
		}

		void BuildMapTextures() {
			int W = WorldW, H = WorldH;
			Color[] px = new Color[W * H];
			for (int ty = 0; ty < MapH; ty++)
				for (int tx = 0; tx < MapW; tx++)
					PaintTile(px, tx, ty);

			Random pr = new Random(4242);
			for (int i = 0; i < buildingRects.Count; i++)
				PaintBuilding(px, buildingRects[i], buildingPal[i], pr);

			// drop shadows cast by rooftops onto the ground (right and bottom)
			const int SH = 12;
			foreach (Rectangle r in buildingRects) {
				int bx = r.X * TileSize, by = r.Y * TileSize, bw = r.Width * TileSize, bh = r.Height * TileSize;
				for (int y = by + 6; y < by + bh + SH; y++)
					for (int x = bx + 6; x < bx + bw + SH; x++) {
						if (x < 0 || y < 0 || x >= W || y >= H) continue;
						if (x < bx + bw && y < by + bh) continue;
						if (tiles[x / TileSize, y / TileSize] == TileType.Building) continue;
						Color c = px[y * W + x];
						px[y * W + x] = new Color((int)(c.R * 0.62f), (int)(c.G * 0.62f), (int)(c.B * 0.66f), 255);
					}
			}

			chunkTex = new Texture2D[ChunksX * ChunksY];
			for (int cy = 0; cy < ChunksY; cy++)
				for (int cx = 0; cx < ChunksX; cx++) {
					Color[] data = new Color[ChunkPx * ChunkPx];
					for (int row = 0; row < ChunkPx; row++)
						Array.Copy(px, (cy * ChunkPx + row) * W + cx * ChunkPx, data, row * ChunkPx, ChunkPx);
					Texture2D t = new Texture2D(GraphicsDevice, ChunkPx, ChunkPx);
					t.SetData(data);
					chunkTex[cy * ChunksX + cx] = t;
				}

			Color[] mp = new Color[MapW * MapH];
			for (int y = 0; y < MapH; y++)
				for (int x = 0; x < MapW; x++) {
					Color c;
					switch (tiles[x, y]) {
						case TileType.Road: c = new Color(58, 58, 64); break;
						case TileType.Sidewalk: c = new Color(150, 148, 140); break;
						case TileType.Grass: c = new Color(70, 125, 60); break;
						default: c = new Color(105, 88, 82); break;
					}
					mp[y * MapW + x] = c;
				}
			miniTex = new Texture2D(GraphicsDevice, MapW, MapH);
			miniTex.SetData(mp);
		}

		void PaintTile(Color[] px, int tx, int ty) {
			int W = WorldW, H = WorldH, x0 = tx * TileSize, y0 = ty * TileSize;
			TileType t = tiles[tx, ty];
			if (t == TileType.Road) {
				for (int yy = 0; yy < TileSize; yy++)
					for (int xx = 0; xx < TileSize; xx++) {
						int gx = x0 + xx, gy = y0 + yy;
						int v = 58 + Gfx.Hash(gx, gy, 1) % 9 - 4;
						if (Gfx.Hash(gx >> 4, gy >> 4, 9) % 11 == 0) v -= 4;
						px[gy * W + gx] = new Color(v, v, v + 4);
					}
				bool rowRoad = IsRoadIdx(ty), colRoad = IsRoadIdx(tx);
				Color yellow = new Color(222, 186, 40), edge = new Color(125, 125, 122), zebra = new Color(205, 205, 200);
				if (rowRoad && !colRoad) {
					if (IsCrosswalk(tx, ty)) {
						for (int j = 0; j < 5; j++) Gfx.Rect(px, W, H, x0 + 6, y0 + 4 + j * 12, 52, 6, zebra);
					}
					else if (ty % 10 == 4) {
						Gfx.Rect(px, W, H, x0, y0 + 61, TileSize, 2, yellow);
						Gfx.Rect(px, W, H, x0, y0 + 4, TileSize, 2, edge);
					}
					else {
						Gfx.Rect(px, W, H, x0, y0 + 1, TileSize, 2, yellow);
						Gfx.Rect(px, W, H, x0, y0 + 58, TileSize, 2, edge);
					}
				}
				else if (colRoad && !rowRoad) {
					if (IsCrosswalk(tx, ty)) {
						for (int j = 0; j < 5; j++) Gfx.Rect(px, W, H, x0 + 4 + j * 12, y0 + 6, 6, 52, zebra);
					}
					else if (tx % 10 == 4) {
						Gfx.Rect(px, W, H, x0 + 61, y0, 2, TileSize, yellow);
						Gfx.Rect(px, W, H, x0 + 4, y0, 2, TileSize, edge);
					}
					else {
						Gfx.Rect(px, W, H, x0 + 1, y0, 2, TileSize, yellow);
						Gfx.Rect(px, W, H, x0 + 58, y0, 2, TileSize, edge);
					}
				}
			}
			else if (t == TileType.Sidewalk) {
				for (int yy = 0; yy < TileSize; yy++)
					for (int xx = 0; xx < TileSize; xx++) {
						int gx = x0 + xx, gy = y0 + yy;
						int b = 152 + Gfx.Hash(gx, gy, 2) % 9 - 4;
						if (xx % 32 == 0 || yy % 32 == 0) b -= 16;
						px[gy * W + gx] = new Color(b, b - 2, b - 8);
					}
				Color light = new Color(198, 196, 188), dark = new Color(92, 92, 92);
				for (int d = 0; d < 4; d++) {
					int nx = tx + DI[d], ny = ty + DJ[d];
					if (nx < 0 || ny < 0 || nx >= MapW || ny >= MapH || tiles[nx, ny] != TileType.Road) continue;
					if (d == 0) { Gfx.Rect(px, W, H, x0 + 59, y0, 4, TileSize, light); Gfx.Rect(px, W, H, x0 + 63, y0, 1, TileSize, dark); }
					else if (d == 1) { Gfx.Rect(px, W, H, x0, y0 + 59, TileSize, 4, light); Gfx.Rect(px, W, H, x0, y0 + 63, TileSize, 1, dark); }
					else if (d == 2) { Gfx.Rect(px, W, H, x0 + 1, y0, 4, TileSize, light); Gfx.Rect(px, W, H, x0, y0, 1, TileSize, dark); }
					else { Gfx.Rect(px, W, H, x0, y0 + 1, TileSize, 4, light); Gfx.Rect(px, W, H, x0, y0, TileSize, 1, dark); }
				}
			}
			else if (t == TileType.Grass) {
				for (int yy = 0; yy < TileSize; yy++)
					for (int xx = 0; xx < TileSize; xx++) {
						int gx = x0 + xx, gy = y0 + yy;
						int n = Gfx.Hash(gx, gy, 3);
						int g = 126 + n % 15 - 7;
						Color c = new Color(72 + n % 7 - 3, g, 58 + n % 5 - 2);
						if (n % 97 == 0) c = new Color(110, 162, 84);
						if (n % 521 == 0) c = new Color(240, 230, 120);
						px[gy * W + gx] = c;
					}
			}
			else {
				Gfx.Rect(px, W, H, x0, y0, TileSize, TileSize, new Color(60, 60, 65));
			}
		}

		void PaintBuilding(Color[] px, Rectangle tr, int pal, Random r) {
			int W = WorldW, H = WorldH;
			int x = tr.X * TileSize, y = tr.Y * TileSize, w = tr.Width * TileSize, h = tr.Height * TileSize;
			Color roof = RoofPalette[pal % RoofPalette.Length];
			Gfx.Rect(px, W, H, x, y, w, h, Gfx.Mul(roof, 0.5f));
			Gfx.Rect(px, W, H, x, y, w, 1, Gfx.Mul(roof, 0.3f));
			Gfx.Rect(px, W, H, x, y + h - 1, w, 1, Gfx.Mul(roof, 0.3f));
			Gfx.Rect(px, W, H, x, y, 1, h, Gfx.Mul(roof, 0.3f));
			Gfx.Rect(px, W, H, x + w - 1, y, 1, h, Gfx.Mul(roof, 0.3f));
			int ins = 6;
			for (int yy = y + ins; yy < y + h - ins; yy++)
				for (int xx = x + ins; xx < x + w - ins; xx++) {
					int n = Gfx.Hash(xx, yy, 5) % 7 - 3;
					px[yy * W + xx] = new Color(roof.R + n, roof.G + n, roof.B + n);
				}
			Gfx.Rect(px, W, H, x + ins, y + ins, w - 2 * ins, 2, Gfx.Mul(roof, 1.22f));
			Gfx.Rect(px, W, H, x + ins, y + ins, 2, h - 2 * ins, Gfx.Mul(roof, 1.15f));
			Gfx.Rect(px, W, H, x + ins, y + h - ins - 2, w - 2 * ins, 2, Gfx.Mul(roof, 0.7f));
			Gfx.Rect(px, W, H, x + w - ins - 2, y + ins, 2, h - 2 * ins, Gfx.Mul(roof, 0.76f));
			int pi = 16;
			Color pl = Gfx.Mul(roof, 0.8f);
			Gfx.Rect(px, W, H, x + pi, y + pi, w - 2 * pi, 1, pl);
			Gfx.Rect(px, W, H, x + pi, y + h - pi, w - 2 * pi, 1, pl);
			Gfx.Rect(px, W, H, x + pi, y + pi, 1, h - 2 * pi, pl);
			Gfx.Rect(px, W, H, x + w - pi, y + pi, 1, h - 2 * pi, pl);

			int count = tr.Width * tr.Height * 2 + 2;
			for (int k = 0; k < count; k++) {
				int kind = r.Next(4);
				int dx = x + 22 + r.Next(Math.Max(1, w - 70));
				int dy = y + 22 + r.Next(Math.Max(1, h - 70));
				Color shadow = Gfx.Mul(roof, 0.58f);
				switch (kind) {
					case 0:
						Gfx.Rect(px, W, H, dx + 3, dy + 3, 20, 16, shadow);
						Gfx.Rect(px, W, H, dx, dy, 20, 16, new Color(176, 180, 186));
						Gfx.Rect(px, W, H, dx + 1, dy + 1, 18, 14, new Color(150, 155, 162));
						Gfx.Ellipse(px, W, H, dx + 10, dy + 8, 5, 5, new Color(60, 64, 70));
						break;
					case 1:
						Gfx.Rect(px, W, H, dx + 3, dy + 3, 30, 22, shadow);
						Gfx.Rect(px, W, H, dx, dy, 30, 22, new Color(70, 80, 90));
						Gfx.Rect(px, W, H, dx + 2, dy + 2, 26, 18, new Color(140, 185, 210));
						Gfx.Rect(px, W, H, dx + 14, dy + 2, 2, 18, new Color(70, 80, 90));
						Gfx.Rect(px, W, H, dx + 2, dy + 10, 26, 2, new Color(70, 80, 90));
						break;
					case 2:
						Gfx.Ellipse(px, W, H, dx + 3, dy + 3, 7, 7, shadow);
						Gfx.Ellipse(px, W, H, dx, dy, 7, 7, new Color(120, 124, 130));
						Gfx.Ellipse(px, W, H, dx, dy, 4.5f, 4.5f, new Color(40, 40, 44));
						break;
					default:
						Gfx.Ellipse(px, W, H, dx + 3, dy + 3, 12, 12, shadow);
						Gfx.Ellipse(px, W, H, dx, dy, 12, 12, new Color(125, 100, 80));
						Gfx.Ellipse(px, W, H, dx, dy, 9, 9, new Color(150, 122, 98));
						Gfx.Ellipse(px, W, H, dx - 3, dy - 3, 3, 3, new Color(175, 150, 125));
						break;
				}
			}
		}

		// =================================================================== COLLISION / PATHING
		bool IsSolidTile(int tx, int ty) {
			if (tx < 0 || ty < 0 || tx >= MapW || ty >= MapH) return true;
			return tiles[tx, ty] == TileType.Building;
		}

		bool IsSolidAt(Vector2 p) {
			return IsSolidTile((int)Math.Floor(p.X / TileSize), (int)Math.Floor(p.Y / TileSize));
		}

		bool PushOutCircle(ref Vector2 c, float r, out Vector2 normal) {
			normal = Vector2.Zero;
			bool hit = false;
			int x0 = (int)Math.Floor((c.X - r) / TileSize), x1 = (int)Math.Floor((c.X + r) / TileSize);
			int y0 = (int)Math.Floor((c.Y - r) / TileSize), y1 = (int)Math.Floor((c.Y + r) / TileSize);
			for (int ty = y0; ty <= y1; ty++)
				for (int tx = x0; tx <= x1; tx++) {
					if (!IsSolidTile(tx, ty)) continue;
					float left = tx * TileSize, top = ty * TileSize, right = left + TileSize, bottom = top + TileSize;
					float cx = MathHelper.Clamp(c.X, left, right), cy = MathHelper.Clamp(c.Y, top, bottom);
					float dx = c.X - cx, dy = c.Y - cy, d2 = dx * dx + dy * dy;
					if (d2 >= r * r) continue;
					Vector2 n;
					if (d2 > 0.0001f) {
						float d = (float)Math.Sqrt(d2);
						n = new Vector2(dx / d, dy / d);
						c += n * (r - d);
					}
					else {
						float dl = c.X - left, dr = right - c.X, dt = c.Y - top, db = bottom - c.Y;
						float m = Math.Min(Math.Min(dl, dr), Math.Min(dt, db));
						if (m == dl) { n = new Vector2(-1, 0); c.X = left - r; }
						else if (m == dr) { n = new Vector2(1, 0); c.X = right + r; }
						else if (m == dt) { n = new Vector2(0, -1); c.Y = top - r; }
						else { n = new Vector2(0, 1); c.Y = bottom + r; }
					}
					normal += n;
					hit = true;
				}
			if (hit && normal.LengthSquared() > 0.0001f) normal.Normalize();
			return hit;
		}

		bool CircleHitsSolid(Vector2 p, float r) {
			Vector2 q = p, n;
			return PushOutCircle(ref q, r, out n);
		}

		Vector2 MoveCircle(Vector2 pos, Vector2 d, float r) {
			Vector2 np = pos + new Vector2(d.X, 0f);
			if (CircleHitsSolid(np, r)) np = pos;
			Vector2 np2 = np + new Vector2(0f, d.Y);
			if (CircleHitsSolid(np2, r)) np2 = np;
			return np2;
		}

		bool ClearCorridor(Vector2 a, Vector2 b, float hw) {
			Vector2 d = b - a;
			float len = d.Length();
			if (len < 1f) return true;
			d /= len;
			Vector2 n = new Vector2(-d.Y, d.X) * hw;
			for (float s = 0f; s <= len; s += 18f) {
				Vector2 p = a + d * s;
				if (IsSolidAt(p) || IsSolidAt(p + n) || IsSolidAt(p - n)) return false;
			}
			return !IsSolidAt(b);
		}

		bool LineClear(Vector2 a, Vector2 b) { return ClearCorridor(a, b, 0f); }

		static bool SegCircle(Vector2 a, Vector2 b, Vector2 c, float r) {
			Vector2 ab = b - a;
			float len2 = ab.LengthSquared();
			float t = len2 > 0.0001f ? MathHelper.Clamp(Vector2.Dot(c - a, ab) / len2, 0f, 1f) : 0f;
			Vector2 q = a + ab * t;
			return Vector2.DistanceSquared(q, c) <= r * r;
		}

		bool SegHitsCar(Vector2 a, Vector2 b, Car c) {
			for (int k = -1; k <= 1; k++)
				if (SegCircle(a, b, c.CirclePos(k), 14f)) return true;
			return false;
		}

		void FindPath(Point s, Point g, List<Point> res) {
			res.Clear();
			if (IsSolidTile(s.X, s.Y) || IsSolidTile(g.X, g.Y)) return;
			for (int i = 0; i < bfsPrev.Length; i++) bfsPrev[i] = -2;
			int si = s.Y * MapW + s.X, gi = g.Y * MapW + g.X;
			int head = 0, tail = 0;
			bfsQueue[tail++] = si;
			bfsPrev[si] = -1;
			bool found = false;
			while (head < tail) {
				int cur = bfsQueue[head++];
				if (cur == gi) { found = true; break; }
				int cx = cur % MapW, cy = cur / MapW;
				for (int d = 0; d < 4; d++) {
					int nx = cx + DI[d], ny = cy + DJ[d];
					if (nx < 0 || ny < 0 || nx >= MapW || ny >= MapH) continue;
					if (tiles[nx, ny] == TileType.Building) continue;
					int ni = ny * MapW + nx;
					if (bfsPrev[ni] != -2) continue;
					bfsPrev[ni] = cur;
					bfsQueue[tail++] = ni;
				}
			}
			if (!found) return;
			int c2 = gi;
			while (c2 != -1) { res.Add(new Point(c2 % MapW, c2 / MapW)); c2 = bfsPrev[c2]; }
			res.Reverse();
		}

		Vector2 PathAim(Vector2 from, Vector2 to, List<Point> path, ref float timer, float dt, float halfW) {
			if (ClearCorridor(from, to, halfW)) { path.Clear(); return to; }
			timer -= dt;
			if (timer <= 0f || path.Count == 0) {
				timer = 0.5f;
				FindPath(TileOf(from), TileOf(to), path);
			}
			if (path.Count == 0) return to;
			while (path.Count > 1 && Vector2.Distance(from, TileCenter(path[0])) < 40f) path.RemoveAt(0);
			Vector2 aim = TileCenter(path[0]);
			int lim = Math.Min(path.Count, 7);
			for (int k = 1; k < lim; k++) {
				Vector2 pc = TileCenter(path[k]);
				if (ClearCorridor(from, pc, halfW)) aim = pc; else break;
			}
			return aim;
		}

		// =================================================================== GAME RESET / SPAWNING
		Car MakeCar(CarStyle style, int colorIdx) {
			Car c = new Car();
			c.Style = style;
			switch (style) {
				case CarStyle.Sedan:
					c.Tex = sedanTex[colorIdx % sedanTex.Length];
					c.MaxSpeed = 360f; c.Accel = 250f; c.TurnRate = 2.6f; c.Mass = 1f; c.MaxHealth = 100f; c.Cruise = 165f; c.Grip = 6f;
					break;
				case CarStyle.Sports:
					c.Tex = sportsTex[colorIdx % sportsTex.Length];
					c.MaxSpeed = 540f; c.Accel = 340f; c.TurnRate = 3.0f; c.Mass = 0.85f; c.MaxHealth = 85f; c.Cruise = 215f; c.Grip = 6.5f;
					break;
				case CarStyle.Taxi:
					c.Tex = taxiTex;
					c.MaxSpeed = 410f; c.Accel = 280f; c.TurnRate = 2.7f; c.Mass = 1f; c.MaxHealth = 100f; c.Cruise = 190f; c.Grip = 6f;
					break;
				case CarStyle.Van:
					c.Tex = vanTex[colorIdx % vanTex.Length];
					c.MaxSpeed = 320f; c.Accel = 200f; c.TurnRate = 2.1f; c.Mass = 1.6f; c.MaxHealth = 130f; c.Cruise = 140f; c.Grip = 5.5f;
					break;
				default:
					c.Tex = policeTex;
					c.MaxSpeed = 470f; c.Accel = 310f; c.TurnRate = 2.9f; c.Mass = 1.15f; c.MaxHealth = 110f; c.Cruise = 190f; c.Grip = 6.2f;
					c.IsPolice = true;
					break;
			}
			c.Health = c.MaxHealth;
			c.Cruise *= Rf(0.88f, 1.12f);
			return c;
		}

		void ResetGame() {
			cars.Clear(); peds.Clear(); bullets.Clear(); particles.Clear(); decals.Clear(); pickups.Clear(); floatTexts.Clear();
			for (int i = 0; i < skids.Length; i++) skids[i].Alpha = 0f;
			cash = 0; wanted = 0f; evadeTimer = 0f; starFlash = 0f; shake = 0f; hurtFlash = 0f;
			deathTimer = 0f; mouseAimTimer = 0f; spawnTimer = 0f; helpTimer = 0f;
			phase = GamePhase.Playing;
			playerCar = null;
			player = new Player();
			player.Pos = new Vector2(1062f, 1152f);
			player.Angle = MathHelper.Pi;

			Car start = MakeCar(CarStyle.Sports, 0);
			start.Pos = new Vector2(992f, 1178f);
			start.Angle = -MathHelper.PiOver2;
			cars.Add(start);

			for (int i = 0; i < 14; i++) SpawnCivilCar(true);
			for (int i = 0; i < 26; i++) SpawnPed(true);
			SpawnPickups();

			camPos = player.Pos;
			zoom = 1.25f;
			UpdateCamera(0f, true);
		}

		void SpawnPickups() {
			for (int i = 0; i < 6; i++) {
				Point t = walkSpawnTiles[rng.Next(walkSpawnTiles.Count)];
				Pickup pk = new Pickup();
				pk.Pos = TileCenter(t);
				pickups.Add(pk);
			}
		}

		int ChooseOut(int i, int j, int dIn) {
			int[] opts = { dIn, (dIn + 1) % 4, (dIn + 3) % 4 };
			float[] w = { 5f, 2f, 2f };
			float tot = 0f;
			for (int k = 0; k < 3; k++) {
				if (NodeValid(i + DI[opts[k]], j + DJ[opts[k]])) tot += w[k]; else w[k] = 0f;
			}
			if (tot <= 0f) return dIn;
			float r = (float)rng.NextDouble() * tot;
			for (int k = 0; k < 3; k++) {
				if (w[k] <= 0f) continue;
				r -= w[k];
				if (r <= 0f) return opts[k];
			}
			return dIn;
		}

		bool SpawnCivilCar(bool initial) {
			for (int a = 0; a < 60; a++) {
				int i = rng.Next(4), j = rng.Next(4), d = rng.Next(4);
				int ni = i + DI[d], nj = j + DJ[d];
				if (!NodeValid(ni, nj)) continue;
				float s = 120f + (float)rng.NextDouble() * 400f;
				Vector2 pos = NodeCenter(i, j) + Dirs[d] * s + Dirs[(d + 1) % 4] * 32f;
				float pd = Vector2.Distance(pos, player.Pos);
				if (initial ? pd < 260f : (pd < 750f || InView(pos, 160f))) continue;
				bool clear = true;
				foreach (Car o in cars)
					if (Vector2.DistanceSquared(o.Pos, pos) < 100f * 100f) { clear = false; break; }
				if (!clear) continue;

				double r = rng.NextDouble();
				CarStyle st = r < 0.42 ? CarStyle.Sedan : (r < 0.60 ? CarStyle.Sports : (r < 0.82 ? CarStyle.Taxi : CarStyle.Van));
				Car c = MakeCar(st, rng.Next(6));
				c.Pos = pos;
				c.Angle = AngleOf(Dirs[d]);
				c.Vel = Dirs[d] * c.Cruise * 0.7f;
				c.HasDriver = true;
				c.NodeI = ni; c.NodeJ = nj; c.HeadDir = d;
				c.Route.Add(LaneEntry(ni, nj, d));
				c.PendingOut = ChooseOut(ni, nj, d);
				cars.Add(c);
				return true;
			}
			return false;
		}

		void SpawnPolice() {
			for (int a = 0; a < 60; a++) {
				int i = rng.Next(4), j = rng.Next(4), d = rng.Next(4);
				int ni = i + DI[d], nj = j + DJ[d];
				if (!NodeValid(ni, nj)) continue;
				float s = 120f + (float)rng.NextDouble() * 400f;
				Vector2 pos = NodeCenter(i, j) + Dirs[d] * s + Dirs[(d + 1) % 4] * 32f;
				float pd = Vector2.Distance(pos, player.Pos);
				if (pd < 600f || pd > 1700f || InView(pos, 200f)) continue;
				bool clear = true;
				foreach (Car o in cars)
					if (Vector2.DistanceSquared(o.Pos, pos) < 100f * 100f) { clear = false; break; }
				if (!clear) continue;
				Car c = MakeCar(CarStyle.Police, 0);
				c.Pos = pos;
				c.Angle = AngleOf(Dirs[d]);
				c.Vel = Dirs[d] * 120f;
				c.HasDriver = true;
				cars.Add(c);
				return;
			}
		}

		void SpawnPed(bool initial) {
			for (int a = 0; a < 40; a++) {
				Point t = walkSpawnTiles[rng.Next(walkSpawnTiles.Count)];
				Vector2 pos = TileCenter(t) + RandOffset(16f);
				float pd = Vector2.Distance(pos, player.Pos);
				if (initial ? pd < 200f : (pd < 600f || InView(pos, 120f))) continue;
				Ped p = new Ped();
				p.Pos = pos;
				p.Variant = rng.Next(8);
				p.WalkSpeed = Rf(52f, 86f);
				p.TargetTile = t;
				p.Dir = rng.Next(4);
				p.Phase = Rf(0f, 10f);
				p.Angle = p.Dir * MathHelper.PiOver2;
				PickNextTile(p);
				peds.Add(p);
				return;
			}
		}

		// =================================================================== MAIN UPDATE
		protected override void Update(GameTime gameTime) {
			float dt = Math.Min((float)gameTime.ElapsedGameTime.TotalSeconds, 0.05f);
			pks = ks; pms = ms;
			ks = Keyboard.GetState();
			ms = Mouse.GetState();
			if (Down(Keys.Escape)) Exit();
			if (!IsActive) { base.Update(gameTime); return; }

			time += dt;
			helpTimer += dt;
			if (phase == GamePhase.Wasted) {
				deathTimer += dt;
				if (Pressed(Keys.R)) { ResetGame(); base.Update(gameTime); return; }
			}

			UpdatePlayer(dt);
			UpdateCars(dt);
			CarCollisions();
			CarsVsPeople(dt);
			UpdatePeds(dt);
			UpdateBullets(dt);
			UpdateEffects(dt);
			UpdateWanted(dt);
			UpdateSpawns(dt);

			cars.RemoveAll(c => c.Remove && c != playerCar);
			peds.RemoveAll(p => p.Dead);
			bullets.RemoveAll(b => b.Dead);

			if (phase == GamePhase.Playing && player.Health <= 0f) KillPlayer();
			UpdateCamera(dt, false);
			base.Update(gameTime);
		}

		// =================================================================== PLAYER
		void UpdatePlayer(float dt) {
			player.MuzzleTimer = Math.Max(0f, player.MuzzleTimer - dt);
			player.FireCd -= dt;
			player.RamCooldown -= dt;
			if (phase != GamePhase.Playing) return;

			if (ms.X != pms.X || ms.Y != pms.Y || ms.LeftButton == ButtonState.Pressed) mouseAimTimer = 2.5f;
			else mouseAimTimer = Math.Max(0f, mouseAimTimer - dt);

			bool interact = Pressed(Keys.E) || Pressed(Keys.Enter);
			switch (player.Mode) {
				case PlayerMode.OnFoot:
					if (interact) {
						Car target = FindNearestEnterableCar();
						if (target != null) { EnterCar(target); break; }
					}
					UpdateOnFoot(dt);
					break;
				case PlayerMode.Entering: {
						transTimer -= dt;
						float t = 1f - MathHelper.Clamp(transTimer / 0.28f, 0f, 1f);
						t = t * t * (3f - 2f * t);
						player.Pos = Vector2.Lerp(exitFrom, playerCar.Pos, t);
						if (transTimer <= 0f) player.Mode = PlayerMode.InCar;
						break;
					}
				case PlayerMode.InCar:
					player.Pos = playerCar.Pos;
					player.Angle = playerCar.Angle;
					if (interact) ExitCar();
					break;
				case PlayerMode.Exiting: {
						transTimer -= dt;
						float t = 1f - MathHelper.Clamp(transTimer / 0.22f, 0f, 1f);
						player.Pos = Vector2.Lerp(exitFrom, exitTo, t);
						if (transTimer <= 0f) player.Mode = PlayerMode.OnFoot;
						break;
					}
			}
		}

		void UpdateOnFoot(float dt) {
			Vector2 mv = Vector2.Zero;
			if (Down(Keys.W) || Down(Keys.Up)) mv.Y -= 1f;
			if (Down(Keys.S) || Down(Keys.Down)) mv.Y += 1f;
			if (Down(Keys.A) || Down(Keys.Left)) mv.X -= 1f;
			if (Down(Keys.D) || Down(Keys.Right)) mv.X += 1f;
			bool moving = mv.LengthSquared() > 0f;
			if (moving) mv.Normalize();
			const float speed = 135f;
			player.Pos = MoveCircle(player.Pos, mv * speed * dt, 7f);

			Vector2 mouseWorld = Vector2.Transform(new Vector2(ms.X, ms.Y), Matrix.Invert(camMatrix));
			bool useMouse = mouseAimTimer > 0f;
			float targetAng = player.Angle;
			if (useMouse) targetAng = AngleOf(mouseWorld - player.Pos);
			else if (moving) targetAng = AngleOf(mv);
			player.Angle = RotateToward(player.Angle, targetAng, (useMouse ? 24f : 12f) * dt);
			if (moving) player.Phase += speed * dt * 0.14f;

			// keep out of cars and walls
			foreach (Car c in cars) {
				if (Vector2.DistanceSquared(c.Pos, player.Pos) > 80f * 80f) continue;
				for (int k = -1; k <= 1; k++) {
					Vector2 cp = c.CirclePos(k);
					Vector2 d = player.Pos - cp;
					float dist = d.Length();
					if (dist < 21f) {
						if (dist < 0.01f) d = new Vector2(1f, 0f); else d /= dist;
						player.Pos = cp + d * 21f;
					}
				}
			}
			Vector2 q = player.Pos, n;
			if (PushOutCircle(ref q, 7f, out n)) player.Pos = q;

			bool fire = Down(Keys.Space) || ms.LeftButton == ButtonState.Pressed;
			if (fire && player.FireCd <= 0f) Shoot();
		}

		void Shoot() {
			float ang = player.Angle + Rf(-0.02f, 0.02f);
			Vector2 dir = new Vector2((float)Math.Cos(ang), (float)Math.Sin(ang));
			Vector2 right = new Vector2(-dir.Y, dir.X);
			Vector2 muzzle = player.Pos + dir * 17f + right * 3.5f;
			if (IsSolidAt(muzzle)) muzzle = player.Pos;
			Bullet b = new Bullet();
			b.Pos = muzzle; b.Prev = muzzle; b.Vel = dir * 1400f; b.Life = 0.55f; b.FromPlayer = true; b.Damage = 10f;
			bullets.Add(b);
			player.FireCd = 0.2f;
			player.MuzzleTimer = 0.06f;
			Alarm(player.Pos, 480f);
			shake = Math.Max(shake, 0.04f);
		}

		Car FindNearestEnterableCar() {
			Car best = null;
			float bd = 52f;
			foreach (Car c in cars) {
				if (c.Wrecked || c.IsPlayerDriven) continue;
				for (int k = -1; k <= 1; k++) {
					float d = Vector2.Distance(player.Pos, c.CirclePos(k));
					if (d < bd) { bd = d; best = c; }
				}
			}
			return best;
		}

		void EnterCar(Car c) {
			if (c.HasDriver) EjectDriver(c);
			c.HasDriver = false;
			c.Route.Clear();
			c.Path.Clear();
			c.IsPlayerDriven = true;
			c.PanicTimer = 0f;
			playerCar = c;
			player.Mode = PlayerMode.Entering;
			exitFrom = player.Pos;
			transTimer = 0.28f;
			player.Angle = AngleOf(c.Pos - player.Pos);
		}

		void EjectDriver(Car c) {
			Vector2 door = c.Pos - c.Right * 36f;
			if (CircleHitsSolid(door, 6f)) door = c.Pos + c.Right * 36f;
			if (CircleHitsSolid(door, 6f)) door = c.Pos - c.Fwd * 40f;
			Ped p = new Ped();
			p.Pos = door;
			p.Variant = rng.Next(8);
			p.Angle = AngleOf(door - c.Pos);
			p.WalkSpeed = Rf(52f, 86f);
			if (c.IsPolice) {
				p.IsCop = true; p.Variant = 8; p.Health = 40f; p.State = PedState.Attack; p.ShootTimer = 0.8f;
				AddWanted(1.0f);
			}
			else {
				p.State = PedState.Flee; p.FleeTimer = 5f; p.FleeFrom = c.Pos;
				AddWanted(0.3f);
			}
			peds.Add(p);
			AddFloat("CARJACK!", c.Pos, new Color(255, 120, 60));
		}

		void ExitCar() {
			Car c = playerCar;
			Vector2 spot = FindExitSpot(c);
			exitFrom = c.Pos;
			exitTo = spot;
			transTimer = 0.22f;
			player.Mode = PlayerMode.Exiting;
			player.Angle = AngleOf(spot - c.Pos);
			c.IsPlayerDriven = false;
			c.HasDriver = false;
			float spd = c.Vel.Length();
			playerCar = null;
			player.Pos = exitFrom;
			if (spd > 260f) HurtPlayer(Math.Min(25f, (spd - 260f) * 0.1f));
		}

		bool OverlapsAnyCar(Vector2 p, Car ignore) {
			foreach (Car o in cars) {
				if (o == ignore) continue;
				for (int k = -1; k <= 1; k++)
					if (Vector2.DistanceSquared(p, o.CirclePos(k)) < 22f * 22f) return true;
			}
			return false;
		}

		Vector2 FindExitSpot(Car c) {
			Vector2 r = c.Right, f = c.Fwd;
			Vector2[] cand =
			{
				c.Pos - r * 42f, c.Pos + r * 42f, c.Pos - r * 72f, c.Pos + r * 72f,
				c.Pos - f * 50f, c.Pos + f * 50f, c.Pos - r * 42f - f * 30f, c.Pos + r * 42f - f * 30f
			};
			Vector2 best = c.Pos;
			int bs = -1;
			foreach (Vector2 p in cand) {
				if (CircleHitsSolid(p, 8f)) continue;
				if (OverlapsAnyCar(p, c)) continue;
				Point t = TileOf(p);
				TileType tt = tiles[t.X, t.Y];
				int s = (tt == TileType.Sidewalk || tt == TileType.Grass) ? 3 : 1;
				if (s > bs) { bs = s; best = p; }
			}
			return best;
		}

		void HurtPlayer(float dmg) {
			if (phase != GamePhase.Playing) return;
			player.Health -= dmg;
			hurtFlash = 0.4f;
			shake = Math.Max(shake, 0.25f);
			if (player.Health <= 0f) { player.Health = 0f; KillPlayer(); }
		}

		void KillPlayer() {
			if (phase == GamePhase.Wasted) return;
			phase = GamePhase.Wasted;
			deathTimer = 0f;
			if (playerCar != null) {
				player.Pos = FindExitSpot(playerCar);
				playerCar.IsPlayerDriven = false;
				playerCar = null;
			}
			player.Mode = PlayerMode.OnFoot;
			AddBlood(player.Pos);
		}

		void ForceExitPlayer(Car c) {
			player.Pos = FindExitSpot(c);
			player.Mode = PlayerMode.OnFoot;
			c.IsPlayerDriven = false;
			playerCar = null;
		}

		// =================================================================== WANTED / CASH
		void AddWanted(float v) {
			int before = (int)wanted;
			wanted = Math.Min(5.99f, wanted + v);
			evadeTimer = 0f;
			if ((int)wanted > before) starFlash = 2f;
		}

		void AddCash(int amt, Vector2 at) {
			cash += amt;
			AddFloat("+$" + amt, at, new Color(120, 235, 90));
		}

		void AddFloat(string text, Vector2 at, Color col) {
			FloatText f = new FloatText();
			f.Pos = at; f.Text = text; f.Life = 1.3f; f.Color = col;
			floatTexts.Add(f);
		}

		void UpdateWanted(float dt) {
			starFlash = Math.Max(0f, starFlash - dt);
			if (wanted <= 0f || phase != GamePhase.Playing) { evadeTimer = 0f; return; }
			bool near = false;
			foreach (Car c in cars)
				if (c.IsPolice && c.HasDriver && !c.Wrecked && Vector2.DistanceSquared(c.Pos, player.Pos) < 560f * 560f) { near = true; break; }
			if (!near)
				foreach (Ped p in peds)
					if (p.IsCop && !p.Dead && Vector2.DistanceSquared(p.Pos, player.Pos) < 560f * 560f) { near = true; break; }
			if (near) evadeTimer = 0f; else evadeTimer += dt;
			if (evadeTimer > 6f) wanted = Math.Max(0f, wanted - 0.22f * dt);
		}

		int CountCops() {
			int n = 0;
			foreach (Ped p in peds) if (p.IsCop && !p.Dead) n++;
			return n;
		}

		void UpdateSpawns(float dt) {
			spawnTimer -= dt;
			if (spawnTimer > 0f) return;
			spawnTimer = 1.2f;
			int civ = 0, pol = 0, civPeds = 0;
			foreach (Car c in cars) {
				if (c.Wrecked) continue;
				if (c.IsPolice && c.HasDriver) pol++;
				else if (c.HasDriver) civ++;
			}
			foreach (Ped p in peds) if (!p.IsCop && !p.Dead) civPeds++;
			if (civ < 14) SpawnCivilCar(false);
			if (civPeds < 26) SpawnPed(false);
			int want = wanted <= 0f ? 0 : Math.Min(6, (int)wanted + 1);
			if (pol < want && phase == GamePhase.Playing) SpawnPolice();

			foreach (Car c in cars) {
				if (c == playerCar) continue;
				bool far = Vector2.DistanceSquared(c.Pos, player.Pos) > 1700f * 1700f;
				if (!c.HasDriver && !c.IsPlayerDriven && !c.Wrecked && far && !InView(c.Pos, 200f)) c.Remove = true;
				if (c.IsPolice && c.HasDriver && wanted <= 0f && !InView(c.Pos, 150f)) c.Remove = true;
			}
			foreach (Ped p in peds)
				if (p.IsCop && wanted <= 0f && !InView(p.Pos, 100f)) p.Dead = true;
		}

		// =================================================================== CARS
		void UpdateCars(float dt) {
			foreach (Car c in cars) {
				c.HitCooldown = Math.Max(0f, c.HitCooldown - dt);
				if (c.Wrecked) {
					c.WreckTimer -= dt;
					if (c.WreckTimer <= 0f) c.Remove = true;
				}
				else if (c.IsPlayerDriven) {
					if (player.Mode == PlayerMode.InCar && phase == GamePhase.Playing) {
						float th = 0f, st = 0f;
						if (Down(Keys.W) || Down(Keys.Up)) th += 1f;
						if (Down(Keys.S) || Down(Keys.Down)) th -= 1f;
						if (Down(Keys.A) || Down(Keys.Left)) st -= 1f;
						if (Down(Keys.D) || Down(Keys.Right)) st += 1f;
						c.InThrottle = th; c.InSteer = st; c.InHandbrake = Down(Keys.Space);
					}
					else { c.InThrottle = 0f; c.InSteer = 0f; c.InHandbrake = true; }
				}
				else if (c.HasDriver) {
					if (c.IsPolice) UpdatePoliceAI(c, dt); else UpdateCivilAI(c, dt);
				}
				else { c.InThrottle = 0f; c.InSteer = 0f; c.InHandbrake = true; }

				UpdateCarPhysics(c, dt);
				ResolveCarWorld(c);
				CarEffects(c, dt);
			}
		}

		void UpdateCarPhysics(Car c, float dt) {
			Vector2 f0 = c.Fwd, r0 = c.Right;
			float fs = Vector2.Dot(c.Vel, f0), ls = Vector2.Dot(c.Vel, r0);
			if (c.Wrecked) {
				c.Vel *= (float)Math.Exp(-2.2f * dt);
				c.Spin *= (float)Math.Exp(-3f * dt);
				c.Angle += c.Spin * dt;
				c.Pos += c.Vel * dt;
				return;
			}
			c.Steer += (c.InSteer - c.Steer) * Math.Min(1f, 10f * dt);
			float th = c.InThrottle;
			if (th > 0.01f) {
				if (fs < c.MaxSpeed) fs += c.Accel * th * (1f - Math.Max(0f, fs) / c.MaxSpeed * 0.6f) * dt;
			}
			else if (th < -0.01f) {
				if (fs > 6f) fs = Math.Max(0f, fs + c.BrakePower * th * dt);
				else if (fs > -c.MaxSpeed * 0.35f) fs += c.Accel * 0.55f * th * dt;
			}
			fs -= fs * 0.22f * dt;
			float rr = 38f * dt;
			if (Math.Abs(fs) <= rr) fs = 0f; else fs -= Math.Sign(fs) * rr;
			if (c.InHandbrake) {
				float hb = 300f * dt;
				if (Math.Abs(fs) <= hb) fs = 0f; else fs -= Math.Sign(fs) * hb;
			}
			c.Vel = f0 * fs + r0 * ls;

			float speedAbs = Math.Abs(fs);
			float steerEff = c.Steer * c.TurnRate * MathHelper.Clamp(fs / 130f, -1f, 1f) *
							 (1f - 0.42f * MathHelper.Clamp(speedAbs / c.MaxSpeed, 0f, 1f));
			if (c.InHandbrake && speedAbs > 70f) steerEff = c.Steer * c.TurnRate * 1.5f * Math.Sign(fs);
			c.Angle += (steerEff + c.Spin) * dt;
			c.Spin *= (float)Math.Exp(-4f * dt);

			Vector2 f1 = c.Fwd, r1 = c.Right;
			float fs2 = Vector2.Dot(c.Vel, f1), ls2 = Vector2.Dot(c.Vel, r1);
			float grip = c.InHandbrake ? 0.9f : c.Grip;
			if (Math.Abs(ls2) > 150f && !c.InHandbrake) grip *= 0.55f;
			ls2 *= (float)Math.Exp(-grip * dt);
			c.Vel = f1 * fs2 + r1 * ls2;
			c.Pos += c.Vel * dt;

			if (Math.Abs(ls2) > 95f && Math.Abs(fs2) > 50f) {
				c.SkidTimer -= dt;
				if (c.SkidTimer <= 0f) {
					c.SkidTimer = 0.035f;
					Vector2 rear = c.Pos - f1 * 20f;
					float ang = AngleOf(c.Vel);
					AddSkid(rear + r1 * 10f, ang);
					AddSkid(rear - r1 * 10f, ang);
					if (rng.NextDouble() < 0.45)
						AddParticle(rear + RandOffset(6f), RandOffset(14f), 0.6f, 6f, 17f,
									new Color(210, 210, 210, 80), new Color(210, 210, 210, 0), false, 1.5f);
				}
			}
		}

		void ResolveCarWorld(Car c) {
			for (int iter = 0; iter < 2; iter++)
				for (int k = -1; k <= 1; k++) {
					Vector2 cp = c.CirclePos(k), orig = cp, n;
					if (!PushOutCircle(ref cp, 14f, out n)) continue;
					c.Pos += cp - orig;
					float vn = Vector2.Dot(c.Vel, n);
					if (vn >= 0f) continue;
					float impact = -vn;
					c.Vel -= n * vn * 1.35f;
					Vector2 tg = new Vector2(-n.Y, n.X);
					c.Vel -= tg * Vector2.Dot(c.Vel, tg) * 0.08f;
					Vector2 lever = c.Fwd * (k * 14f);
					c.Spin = MathHelper.Clamp(c.Spin + Cross(lever, n) * impact * 0.0009f, -3.5f, 3.5f);
					if (impact > 120f && c.HitCooldown <= 0f) {
						c.HitCooldown = 0.25f;
						AddSparks(orig - n * 14f, 6);
						if (c.IsPlayerDriven) shake = Math.Max(shake, Math.Min(0.6f, impact * 0.0015f));
						DamageCar(c, (impact - 120f) * 0.11f, false);
					}
				}
		}

		void CarCollisions() {
			for (int i = 0; i < cars.Count; i++)
				for (int j = i + 1; j < cars.Count; j++) {
					Car a = cars[i], b = cars[j];
					if (Vector2.DistanceSquared(a.Pos, b.Pos) > 80f * 80f) continue;
					for (int ka = -1; ka <= 1; ka++)
						for (int kb = -1; kb <= 1; kb++) {
							Vector2 pa = a.CirclePos(ka), pb = b.CirclePos(kb);
							Vector2 d = pb - pa;
							float dist2 = d.LengthSquared();
							if (dist2 >= 28f * 28f) continue;
							float dist = (float)Math.Sqrt(dist2);
							Vector2 n = dist > 0.001f ? d / dist : a.Fwd;
							float overlap = 28f - dist;
							float ima = 1f / a.EffMass, imb = 1f / b.EffMass, tot = ima + imb;
							a.Pos -= n * overlap * (ima / tot);
							b.Pos += n * overlap * (imb / tot);
							float vn = Vector2.Dot(b.Vel - a.Vel, n);
							if (vn >= 0f) continue;
							float jimp = -1.35f * vn / tot;
							a.Vel -= n * jimp * ima;
							b.Vel += n * jimp * imb;
							Vector2 ra = pa - a.Pos, rb = pb - b.Pos;
							a.Spin = MathHelper.Clamp(a.Spin - Cross(ra, n) * jimp * ima * 0.0008f, -3.5f, 3.5f);
							b.Spin = MathHelper.Clamp(b.Spin + Cross(rb, n) * jimp * imb * 0.0008f, -3.5f, 3.5f);
							float impact = -vn;
							if (impact > 90f) {
								float dmg = (impact - 90f) * 0.09f;
								Vector2 mid = (pa + pb) * 0.5f;
								bool playerInvolved = a.IsPlayerDriven || b.IsPlayerDriven;
								if (a.HitCooldown <= 0f) { a.HitCooldown = 0.3f; DamageCar(a, dmg * (b.EffMass / a.EffMass > 2f ? 2f : 1f), b.IsPlayerDriven); }
								if (b.HitCooldown <= 0f) { b.HitCooldown = 0.3f; DamageCar(b, dmg * (a.EffMass / b.EffMass > 2f ? 2f : 1f), a.IsPlayerDriven); }
								AddSparks(mid, 5);
								if (playerInvolved) shake = Math.Max(shake, Math.Min(0.7f, impact * 0.0018f));
							}
							if (b.IsPlayerDriven && a.HasDriver && !a.IsPolice) a.PanicTimer = 5f;
							if (a.IsPlayerDriven && b.HasDriver && !b.IsPolice) b.PanicTimer = 5f;
						}
				}
		}

		void DamageCar(Car c, float dmg, bool byPlayer) {
			if (c.Wrecked || dmg <= 0f) return;
			if (byPlayer) c.HitByPlayer = true;
			c.Health -= dmg;
			if (c.Health <= 0f) Explode(c);
		}

		void Explode(Car c) {
			if (c.Wrecked) return;
			c.Wrecked = true;
			c.Health = 0f;
			c.WreckTimer = 18f;
			c.InThrottle = 0f; c.InSteer = 0f; c.InHandbrake = false;
			bool wasPlayer = c.IsPlayerDriven;
			c.HasDriver = false;
			bool byPlayer = c.HitByPlayer || wasPlayer;
			if (c.HitByPlayer) {
				AddCash(c.IsPolice ? 600 : 250, c.Pos);
				AddWanted(c.IsPolice ? 1.4f : 0.8f);
			}
			SpawnExplosion(c.Pos);
			shake = Math.Max(shake, 0.8f);
			Alarm(c.Pos, 700f);

			foreach (Ped p in peds) {
				if (p.Dead || Vector2.Distance(p.Pos, c.Pos) > 105f) continue;
				if (p.IsCop) { p.Health -= 40f; if (p.Health <= 0f) KillPed(p, byPlayer); }
				else KillPed(p, byPlayer);
			}
			foreach (Car o in cars) {
				if (o == c || o.Wrecked) continue;
				Vector2 d = o.Pos - c.Pos;
				float dist = d.Length();
				if (dist >= 120f) continue;
				if (dist > 1f) d /= dist;
				o.Vel += d * 260f;
				DamageCar(o, 35f * (1f - dist / 120f) + 10f, byPlayer);
			}
			if (!wasPlayer && phase == GamePhase.Playing && player.Mode == PlayerMode.OnFoot && Vector2.Distance(player.Pos, c.Pos) < 105f)
				HurtPlayer(35f);
			if (wasPlayer) {
				ForceExitPlayer(c);
				HurtPlayer(45f);
			}
			c.Vel *= 0.3f;
			c.Spin = Rf(-2f, 2f);
		}

		void CarEffects(Car c, float dt) {
			c.FxTimer -= dt;
			if (c.FxTimer > 0f) return;
			if (c.Wrecked) {
				c.FxTimer = 0.05f;
				if (c.WreckTimer > 8f) AddFire(c.Pos + RandOffset(10f));
				if (rng.NextDouble() < 0.5) AddSmoke(c.Pos + RandOffset(8f), 1.6f);
			}
			else {
				float hp = c.Health / c.MaxHealth;
				if (hp < 0.4f) {
					c.FxTimer = 0.07f;
					Vector2 hood = c.Pos + c.Fwd * 20f;
					AddSmoke(hood, hp < 0.2f ? 1.3f : 0.8f);
					if (hp < 0.2f) AddFire(hood + RandOffset(3f));
				}
				else c.FxTimer = 0.2f;
			}
		}

		// ------------------------------------------------------------ civilian AI
		void ExtendRoute(Car c) {
			int dIn = c.HeadDir, dOut = c.PendingOut;
			if (!NodeValid(c.NodeI, c.NodeJ) || !NodeValid(c.NodeI + DI[dOut], c.NodeJ + DJ[dOut])) {
				c.Remove = true;
				c.Route.Add(c.Pos + Dirs[dIn] * 50f);
				return;
			}
			Vector2 C = NodeCenter(c.NodeI, c.NodeJ);
			Vector2 entry = LaneEntry(c.NodeI, c.NodeJ, dIn), exit = LaneExit(c.NodeI, c.NodeJ, dOut);
			if (dOut != dIn) {
				Vector2 ctrl;
				if (dOut == (dIn + 1) % 4) ctrl = C + Dirs[(dIn + 1) % 4] * 32f - Dirs[dIn] * 32f;
				else ctrl = C + Dirs[(dIn + 1) % 4] * 32f + Dirs[dIn] * 32f;
				for (int k = 1; k <= 3; k++) {
					float t = k / 4f, u = 1f - t;
					c.Route.Add(entry * (u * u) + ctrl * (2f * u * t) + exit * (t * t));
				}
			}
			c.Route.Add(exit);
			c.NodeI += DI[dOut];
			c.NodeJ += DJ[dOut];
			c.HeadDir = dOut;
			c.Route.Add(LaneEntry(c.NodeI, c.NodeJ, dOut));
			c.PendingOut = ChooseOut(c.NodeI, c.NodeJ, dOut);
		}

		void UpdateCivilAI(Car c, float dt) {
			c.InHandbrake = false;
			c.PanicTimer = Math.Max(0f, c.PanicTimer - dt);
			c.IgnoreTimer = Math.Max(0f, c.IgnoreTimer - dt);
			if (c.Route.Count == 0) ExtendRoute(c);

			Vector2 wp = c.Route[0];
			bool last = c.Route.Count == 1;
			Vector2 hd = Dirs[c.HeadDir];
			float dist = Vector2.Distance(c.Pos, wp);
			bool passed = last && Vector2.Dot(wp - c.Pos, hd) < -8f;
			if (dist < (last ? 38f : 26f) || passed) {
				c.Route.RemoveAt(0);
				if (c.Route.Count == 0) ExtendRoute(c);
				wp = c.Route[0];
				last = c.Route.Count == 1;
				dist = Vector2.Distance(c.Pos, wp);
			}

			Vector2 aim = wp;
			if (last && dist > 150f) {
				if (hd.X != 0f)
					aim = new Vector2(hd.X > 0f ? Math.Min(c.Pos.X + 150f, wp.X) : Math.Max(c.Pos.X - 150f, wp.X), wp.Y);
				else
					aim = new Vector2(wp.X, hd.Y > 0f ? Math.Min(c.Pos.Y + 150f, wp.Y) : Math.Max(c.Pos.Y - 150f, wp.Y));
			}
			float err = MathHelper.WrapAngle(AngleOf(aim - c.Pos) - c.Angle);
			c.InSteer = MathHelper.Clamp(err * 2.6f, -1f, 1f);

			float target = c.Cruise * (c.PanicTimer > 0f ? 1.45f : 1f);
			if (!last) target = Math.Min(target, 100f);
			else if (dist < 170f && c.PendingOut != c.HeadDir) target = Math.Min(target, 115f);
			target *= 1f - 0.55f * MathHelper.Clamp(Math.Abs(err), 0f, 1f);

			float gap = ObstacleGap(c);
			if (gap < 400f) {
				if (gap < 24f) target = 0f;
				else target = Math.Min(target, (gap - 24f) * 1.6f);
			}
			float sp = c.ForwardSpeed;
			if (sp < target - 6f) c.InThrottle = MathHelper.Clamp((target - sp) / 45f, 0.3f, 1f);
			else if (sp > target + 10f) c.InThrottle = sp > 4f ? -MathHelper.Clamp((sp - target) / 60f, 0.35f, 1f) : 0f;
			else c.InThrottle = 0f;

			if (target < 5f && Math.Abs(sp) < 10f) c.BlockedTimer += dt; else c.BlockedTimer = 0f;
			if (c.BlockedTimer > 3.5f) { c.IgnoreTimer = 2.5f; c.BlockedTimer = 0f; }

			if (c.ReverseTimer > 0f) {
				c.ReverseTimer -= dt;
				c.InThrottle = -1f;
				c.InSteer = -c.InSteer;
			}
			else {
				if (target > 30f && Math.Abs(sp) < 12f) c.StuckTimer += dt;
				else c.StuckTimer = Math.Max(0f, c.StuckTimer - dt * 2f);
				if (c.StuckTimer > 2f) { c.ReverseTimer = 1f; c.StuckTimer = 0f; c.StuckCount++; }
				if (c.StuckCount >= 3 && !InView(c.Pos, 120f)) c.Remove = true;
			}
		}

		float PedGap(Car c, Vector2 pos, Vector2 f, Vector2 r, float look) {
			Vector2 rel = pos - c.Pos;
			float fd = Vector2.Dot(rel, f), ld = Math.Abs(Vector2.Dot(rel, r));
			if (fd > 10f && fd < look + 34f && ld < 24f) return fd - 34f;
			return 999f;
		}

		float ObstacleGap(Car c) {
			Vector2 f = c.Fwd, r = c.Right;
			float look = 95f + Math.Max(0f, c.ForwardSpeed) * 0.7f;
			float best = 999f;
			if (c.IgnoreTimer <= 0f) {
				foreach (Car o in cars) {
					if (o == c) continue;
					if (Vector2.DistanceSquared(o.Pos, c.Pos) > (look + 60f) * (look + 60f)) continue;
					for (int k = -1; k <= 1; k++) {
						Vector2 rel = o.CirclePos(k) - c.Pos;
						float fd = Vector2.Dot(rel, f), ld = Math.Abs(Vector2.Dot(rel, r));
						if (fd > 8f && fd < look + 42f && ld < 30f) best = Math.Min(best, fd - 42f);
					}
				}
			}
			foreach (Ped p in peds) {
				if (p.Dead) continue;
				best = Math.Min(best, PedGap(c, p.Pos, f, r, look));
			}
			if (player.Mode != PlayerMode.InCar && phase == GamePhase.Playing)
				best = Math.Min(best, PedGap(c, player.Pos, f, r, look));
			return best;
		}

		// ------------------------------------------------------------ police AI
		void UpdatePoliceAI(Car c, float dt) {
			c.InHandbrake = false;
			if (wanted <= 0.01f || phase != GamePhase.Playing) {
				float s0 = c.ForwardSpeed;
				c.InThrottle = s0 > 5f ? -1f : 0f;
				c.InSteer = 0f;
				c.InHandbrake = s0 < 5f;
				return;
			}
			bool carTarget = playerCar != null && player.Mode == PlayerMode.InCar;
			Vector2 tgt = carTarget ? playerCar.Pos : player.Pos;
			Vector2 tvel = carTarget ? playerCar.Vel : Vector2.Zero;
			float dist = Vector2.Distance(c.Pos, tgt);
			Vector2 lead = tgt + tvel * Math.Min(0.5f, dist / 900f);
			Vector2 aim = PathAim(c.Pos, lead, c.Path, ref c.PathTimer, dt, 17f);
			float err = MathHelper.WrapAngle(AngleOf(aim - c.Pos) - c.Angle);
			c.InSteer = MathHelper.Clamp(err * 2.4f, -1f, 1f);
			float sp = c.ForwardSpeed;
			float th = 1f;
			if (Math.Abs(err) > 1.1f) th = sp > 130f ? -0.6f : 0.55f;
			else if (Math.Abs(err) > 0.6f && sp > 260f) th = 0.2f;

			if (!carTarget && dist < 210f && LineClear(c.Pos, tgt)) {
				th = sp > 15f ? -1f : 0f;
				c.InHandbrake = sp < 60f;
				if (c.OfficersLeft > 0 && sp < 60f) {
					c.OfficerTimer -= dt;
					if (c.OfficerTimer <= 0f && CountCops() < 6) {
						SpawnOfficer(c);
						c.OfficersLeft--;
						c.OfficerTimer = 0.6f;
					}
				}
			}

			if (c.ReverseTimer > 0f) {
				c.ReverseTimer -= dt;
				th = -1f;
				c.InSteer = -c.InSteer;
			}
			else {
				if (Math.Abs(sp) < 25f && th > 0f) c.StuckTimer += dt; else c.StuckTimer = Math.Max(0f, c.StuckTimer - dt);
				if (c.StuckTimer > 1.1f) { c.ReverseTimer = 0.9f; c.StuckTimer = 0f; }
			}
			c.InThrottle = th;
		}

		void SpawnOfficer(Car c) {
			Vector2 spot = c.Pos - c.Right * 38f;
			if (CircleHitsSolid(spot, 7f)) spot = c.Pos + c.Right * 38f;
			if (CircleHitsSolid(spot, 7f)) return;
			Ped p = new Ped();
			p.Pos = spot; p.IsCop = true; p.Variant = 8; p.Health = 40f; p.State = PedState.Attack;
			p.ShootTimer = 0.6f; p.Angle = AngleOf(player.Pos - spot);
			peds.Add(p);
		}

		// =================================================================== PEDESTRIANS
		void CarsVsPeople(float dt) {
			foreach (Car c in cars) {
				if (c.Wrecked) continue;
				float sp = c.Vel.Length();
				if (sp < 45f) continue;
				bool byPlayer = c.IsPlayerDriven;
				foreach (Ped p in peds) {
					if (p.Dead || Vector2.DistanceSquared(p.Pos, c.Pos) > 60f * 60f) continue;
					bool hit = false;
					for (int k = -1; k <= 1; k++)
						if (Vector2.DistanceSquared(p.Pos, c.CirclePos(k)) < 20f * 20f) hit = true;
					if (!hit) continue;
					if (p.IsCop) {
						p.Health -= sp * 0.2f;
						if (p.Health <= 0f) KillPed(p, byPlayer);
						else p.Pos = MoveCircle(p.Pos, Vector2.Normalize(c.Vel) * 18f, 6f);
					}
					else KillPed(p, byPlayer);
					if (byPlayer) shake = Math.Max(shake, 0.25f);
					c.Vel *= 0.985f;
				}
				if (!byPlayer && phase == GamePhase.Playing && player.Mode == PlayerMode.OnFoot && player.RamCooldown <= 0f && sp > 70f) {
					for (int k = -1; k <= 1; k++)
						if (Vector2.DistanceSquared(player.Pos, c.CirclePos(k)) < 21f * 21f) {
							HurtPlayer(MathHelper.Clamp(sp * 0.08f, 6f, 30f));
							player.RamCooldown = 0.6f;
							player.Pos = MoveCircle(player.Pos, Vector2.Normalize(c.Vel) * 26f, 7f);
							break;
						}
				}
			}
		}

		void Alarm(Vector2 pos, float radius) {
			float r2 = radius * radius;
			foreach (Ped p in peds) {
				if (p.IsCop || p.Dead) continue;
				if (Vector2.DistanceSquared(p.Pos, pos) < r2) {
					p.State = PedState.Flee;
					p.FleeTimer = Rf(3.5f, 6f);
					p.FleeFrom = pos;
				}
			}
		}

		void HitPed(Ped p, float dmg) {
			p.Health -= dmg;
			AddBloodBurst(p.Pos, 6);
			if (p.Health <= 0f) KillPed(p, true);
			else AddWanted(0.2f);
		}

		void KillPed(Ped p, bool byPlayer) {
			if (p.Dead) return;
			p.Dead = true;
			AddBlood(p.Pos);
			Decal corpse = new Decal();
			corpse.Tex = pedTex[p.IsCop ? 8 : p.Variant][0];
			corpse.Pos = p.Pos; corpse.Angle = Rf(0f, MathHelper.TwoPi); corpse.Scale = 1.25f; corpse.Tint = new Color(150, 150, 150);
			AddDecal(corpse);
			if (byPlayer) {
				AddCash(p.IsCop ? 500 : 100, p.Pos);
				AddWanted(p.IsCop ? 1.3f : 0.55f);
			}
			Alarm(p.Pos, 350f);
		}

		void UpdatePeds(float dt) {
			foreach (Ped p in peds) {
				if (p.Dead) continue;
				p.MuzzleTimer = Math.Max(0f, p.MuzzleTimer - dt);
				if (p.IsCop) { UpdateCop(p, dt); continue; }
				if (p.State == PedState.Flee) {
					p.FleeTimer -= dt;
					Vector2 away = p.Pos - p.FleeFrom;
					float len = away.Length();
					if (len < 1f) away = new Vector2((float)Math.Cos(p.Phase), (float)Math.Sin(p.Phase)); else away /= len;
					const float sp = 165f;
					Vector2 np = MoveCircle(p.Pos, away * sp * dt, 6f);
					if ((np - p.Pos).LengthSquared() < 0.01f) {
						Vector2 side = new Vector2(-away.Y, away.X) * sp * dt * (p.Variant % 2 == 0 ? 1f : -1f);
						np = MoveCircle(p.Pos, side, 6f);
						if ((np - p.Pos).LengthSquared() < 0.01f) np = MoveCircle(p.Pos, -side, 6f);
					}
					p.Pos = np;
					p.Angle = RotateToward(p.Angle, AngleOf(away), 15f * dt);
					p.Phase += sp * dt * 0.17f;
					if (p.FleeTimer <= 0f) ResumeWalking(p);
				}
				else {
					foreach (Car c in cars) {
						if (c.Wrecked || c.Vel.LengthSquared() < 140f * 140f) continue;
						Vector2 d = p.Pos - c.Pos;
						if (d.LengthSquared() < 150f * 150f && Vector2.Dot(c.Vel, d) > 0f) {
							p.State = PedState.Flee;
							p.FleeTimer = 3f;
							p.FleeFrom = c.Pos;
							break;
						}
					}
					if (p.State == PedState.Walk) WalkStep(p, dt);
				}
			}
		}

		void WalkStep(Ped p, float dt) {
			Vector2 d = p.TargetPos - p.Pos;
			float dist = d.Length();
			if (dist < 4f) { PickNextTile(p); return; }
			d /= dist;
			p.Pos += d * p.WalkSpeed * dt;
			p.Angle = RotateToward(p.Angle, AngleOf(d), 9f * dt);
			p.Phase += p.WalkSpeed * dt * 0.17f;
		}

		void PickNextTile(Ped p) {
			Point ct = p.TargetTile;
			bool onCross = ct.X >= 0 && ct.Y >= 0 && ct.X < MapW && ct.Y < MapH && tiles[ct.X, ct.Y] == TileType.Road;
			float[] w = new float[4];
			float tot = 0f;
			for (int d = 0; d < 4; d++) {
				if (d == (p.Dir + 2) % 4) continue;
				int nx = ct.X + DI[d], ny = ct.Y + DJ[d];
				if (!PedWalkable(nx, ny)) continue;
				bool ntRoad = tiles[nx, ny] == TileType.Road;
				if (onCross) {
					if (d != p.Dir) continue;
					w[d] = 1f;
				}
				else {
					w[d] = d == p.Dir ? 5f : 2f;
					if (ntRoad) w[d] = d == p.Dir ? 1.2f : 0.8f;
				}
				tot += w[d];
			}
			int pick = -1;
			if (tot > 0f) {
				float r = (float)rng.NextDouble() * tot;
				for (int d = 0; d < 4; d++) {
					if (w[d] <= 0f) continue;
					r -= w[d];
					if (r <= 0f) { pick = d; break; }
				}
				if (pick < 0) for (int d = 0; d < 4; d++) if (w[d] > 0f) pick = d;
			}
			else {
				int back = (p.Dir + 2) % 4;
				if (PedWalkable(ct.X + DI[back], ct.Y + DJ[back])) pick = back;
			}
			if (pick < 0) {
				p.TargetPos = TileCenter(ct);
				return;
			}
			p.Dir = pick;
			p.TargetTile = new Point(ct.X + DI[pick], ct.Y + DJ[pick]);
			p.TargetPos = TileCenter(p.TargetTile) + RandOffset(onCross ? 3f : 14f);
		}

		void ResumeWalking(Ped p) {
			Point t = TileOf(p.Pos);
			Point best = t;
			float bd = float.MaxValue;
			bool found = false;
			for (int r = 0; r <= 6 && !found; r++)
				for (int dy = -r; dy <= r; dy++)
					for (int dx = -r; dx <= r; dx++) {
						if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
						int x = t.X + dx, y = t.Y + dy;
						if (!PedWalkable(x, y)) continue;
						float d = Vector2.DistanceSquared(p.Pos, TileCenter(new Point(x, y)));
						if (d < bd) { bd = d; best = new Point(x, y); found = true; }
					}
			if (!found) { p.Dead = true; return; }
			p.State = PedState.Walk;
			p.TargetTile = best;
			p.TargetPos = TileCenter(best) + RandOffset(10f);
			Vector2 dv = p.TargetPos - p.Pos;
			p.Dir = Math.Abs(dv.X) > Math.Abs(dv.Y) ? (dv.X > 0f ? 0 : 2) : (dv.Y > 0f ? 1 : 3);
		}

		void UpdateCop(Ped p, float dt) {
			if (wanted <= 0.01f || phase != GamePhase.Playing) return;
			Vector2 tgt = (playerCar != null && player.Mode == PlayerMode.InCar) ? playerCar.Pos : player.Pos;
			Vector2 to = tgt - p.Pos;
			float dist = to.Length();
			p.ShootTimer -= dt;
			bool los = LineClear(p.Pos, tgt);
			p.Angle = RotateToward(p.Angle, AngleOf(to), 9f * dt);
			if (dist > 150f || !los) {
				Vector2 aim = PathAim(p.Pos, tgt, p.Path, ref p.PathTimer, dt, 9f);
				Vector2 dv = aim - p.Pos;
				if (dv.LengthSquared() > 1f) {
					dv.Normalize();
					p.Pos = MoveCircle(p.Pos, dv * 118f * dt, 6f);
					p.Phase += 118f * dt * 0.17f;
				}
			}
			if (dist < 430f && los && p.ShootTimer <= 0f) {
				p.ShootTimer = Rf(0.7f, 1.4f);
				float ang = AngleOf(to) + Rf(-0.09f, 0.09f);
				Vector2 dir = new Vector2((float)Math.Cos(ang), (float)Math.Sin(ang));
				Vector2 muzzle = p.Pos + dir * 16f;
				Bullet b = new Bullet();
				b.Pos = muzzle; b.Prev = muzzle; b.Vel = dir * 800f; b.Life = 0.7f; b.FromPlayer = false; b.Damage = 8f;
				bullets.Add(b);
				p.MuzzleTimer = 0.06f;
				Alarm(p.Pos, 350f);
			}
		}

		// =================================================================== BULLETS / EFFECTS
		void UpdateBullets(float dt) {
			foreach (Bullet b in bullets) {
				if (b.Dead) continue;
				b.Prev = b.Pos;
				b.Pos += b.Vel * dt;
				b.Life -= dt;
				if (b.Life <= 0f) { b.Dead = true; continue; }
				if (IsSolidAt(b.Pos) || IsSolidAt((b.Pos + b.Prev) * 0.5f)) {
					AddSparks(b.Prev, 4);
					b.Dead = true;
					continue;
				}
				if (b.FromPlayer) {
					foreach (Ped p in peds) {
						if (p.Dead) continue;
						if (SegCircle(b.Prev, b.Pos, p.Pos, 8f)) { HitPed(p, b.Damage); b.Dead = true; break; }
					}
					if (b.Dead) continue;
					foreach (Car c in cars) {
						if (c == playerCar) continue;
						if (SegHitsCar(b.Prev, b.Pos, c)) {
							AddSparks(b.Pos, 4);
							if (c.HasDriver && !c.IsPolice) c.PanicTimer = 6f;
							b.Dead = true;
							DamageCar(c, 9f, true);
							break;
						}
					}
				}
				else {
					if (phase == GamePhase.Playing && player.Mode != PlayerMode.InCar && SegCircle(b.Prev, b.Pos, player.Pos, 9f)) {
						AddBloodBurst(player.Pos, 5);
						HurtPlayer(b.Damage);
						b.Dead = true;
						continue;
					}
					if (playerCar != null && player.Mode == PlayerMode.InCar && SegHitsCar(b.Prev, b.Pos, playerCar)) {
						AddSparks(b.Pos, 3);
						b.Dead = true;
						DamageCar(playerCar, 2.5f, false);
					}
				}
			}
		}

		void UpdateEffects(float dt) {
			hurtFlash = Math.Max(0f, hurtFlash - dt);
			shake = Math.Max(0f, shake - dt * 1.5f);

			for (int i = particles.Count - 1; i >= 0; i--) {
				Particle p = particles[i];
				p.Life -= dt;
				if (p.Life <= 0f) { particles.RemoveAt(i); continue; }
				p.Pos += p.Vel * dt;
				p.Vel *= Math.Max(0f, 1f - p.Drag * dt);
			}
			for (int i = decals.Count - 1; i >= 0; i--) {
				decals[i].Age += dt;
				if (decals[i].Age > 75f) decals.RemoveAt(i);
			}
			for (int i = floatTexts.Count - 1; i >= 0; i--) {
				FloatText f = floatTexts[i];
				f.Life -= dt;
				f.Pos.Y -= 34f * dt;
				if (f.Life <= 0f) floatTexts.RemoveAt(i);
			}
			for (int i = 0; i < skids.Length; i++)
				if (skids[i].Alpha > 0f) skids[i].Alpha = Math.Max(0f, skids[i].Alpha - dt * 0.05f);

			foreach (Pickup pk in pickups) {
				if (!pk.Active) {
					pk.Timer -= dt;
					if (pk.Timer <= 0f) pk.Active = true;
				}
				else if (phase == GamePhase.Playing && player.Health < 100f && Vector2.DistanceSquared(pk.Pos, player.Pos) < 28f * 28f) {
					pk.Active = false;
					pk.Timer = 40f;
					player.Health = Math.Min(100f, player.Health + 40f);
					AddFloat("+HEALTH", pk.Pos, new Color(255, 120, 120));
				}
			}
		}

		void AddParticle(Vector2 pos, Vector2 vel, float life, float s0, float s1, Color c0, Color c1, bool add, float drag) {
			if (particles.Count > 900) particles.RemoveAt(0);
			Particle p = new Particle();
			p.Pos = pos; p.Vel = vel; p.Life = life; p.MaxLife = life; p.S0 = s0; p.S1 = s1; p.C0 = c0; p.C1 = c1; p.Additive = add; p.Drag = drag;
			particles.Add(p);
		}

		void AddSmoke(Vector2 pos, float strength) {
			AddParticle(pos, RandOffset(22f) + new Vector2(0f, -8f), 1.2f * strength, 10f, 28f * strength,
						new Color(90, 90, 90, 150), new Color(55, 55, 55, 0), false, 0.8f);
		}

		void AddFire(Vector2 pos) {
			AddParticle(pos, RandOffset(18f), 0.5f, 16f, 6f, new Color(255, 170, 50, 210), new Color(255, 40, 0, 0), true, 1f);
		}

		void AddSparks(Vector2 pos, int n) {
			for (int i = 0; i < n; i++) {
				float a = Rf(0f, MathHelper.TwoPi), s = Rf(60f, 220f);
				AddParticle(pos, new Vector2((float)Math.Cos(a), (float)Math.Sin(a)) * s, Rf(0.12f, 0.28f), 4f, 1.5f,
							new Color(255, 225, 130, 255), new Color(255, 120, 30, 0), true, 2f);
			}
		}

		void AddBloodBurst(Vector2 pos, int n) {
			for (int i = 0; i < n; i++) {
				float a = Rf(0f, MathHelper.TwoPi), s = Rf(30f, 120f);
				AddParticle(pos, new Vector2((float)Math.Cos(a), (float)Math.Sin(a)) * s, Rf(0.3f, 0.6f), 5f, 8f,
							new Color(150, 0, 0, 220), new Color(100, 0, 0, 0), false, 3f);
			}
		}

		void AddBlood(Vector2 pos) {
			Decal d = new Decal();
			d.Tex = bloodTex[rng.Next(bloodTex.Length)];
			d.Pos = pos; d.Angle = Rf(0f, MathHelper.TwoPi); d.Scale = Rf(1.0f, 1.5f); d.Tint = Color.White;
			AddDecal(d);
			AddBloodBurst(pos, 8);
		}

		void AddDecal(Decal d) {
			if (decals.Count > 160) decals.RemoveAt(0);
			decals.Add(d);
		}

		void AddSkid(Vector2 pos, float angle) {
			skids[skidHead].Pos = pos;
			skids[skidHead].Angle = angle;
			skids[skidHead].Alpha = 0.55f;
			skidHead = (skidHead + 1) % skids.Length;
		}

		void SpawnExplosion(Vector2 pos) {
			for (int i = 0; i < 26; i++) {
				float a = Rf(0f, MathHelper.TwoPi), s = Rf(40f, 300f);
				AddParticle(pos, new Vector2((float)Math.Cos(a), (float)Math.Sin(a)) * s, Rf(0.4f, 0.9f), Rf(24f, 40f), 6f,
							new Color(255, 200, 80, 230), new Color(255, 40, 0, 0), true, 2.5f);
			}
			for (int i = 0; i < 18; i++) {
				float a = Rf(0f, MathHelper.TwoPi), s = Rf(20f, 150f);
				AddParticle(pos, new Vector2((float)Math.Cos(a), (float)Math.Sin(a)) * s, Rf(1f, 2.2f), 30f, 70f,
							new Color(70, 70, 70, 200), new Color(30, 30, 30, 0), false, 1.5f);
			}
			AddParticle(pos, Vector2.Zero, 0.3f, 150f, 260f, new Color(255, 240, 180, 255), new Color(255, 120, 20, 0), true, 0f);
		}

		// =================================================================== CAMERA
		void UpdateCamera(float dt, bool snap) {
			Viewport vp = GraphicsDevice.Viewport;
			Vector2 target = player.Pos;
			float zt = 1.25f;
			if (playerCar != null && (player.Mode == PlayerMode.InCar || player.Mode == PlayerMode.Entering)) {
				float spd = playerCar.Vel.Length();
				target += playerCar.Vel * 0.32f;
				zt = 1.1f - 0.46f * MathHelper.Clamp(spd / 520f, 0f, 1f);
			}
			float k = snap ? 1f : 1f - (float)Math.Exp(-6.5f * dt);
			camPos += (target - camPos) * k;
			zoom += (zt - zoom) * (snap ? 1f : 1f - (float)Math.Exp(-2.2f * dt));
			zoom = MathHelper.Clamp(zoom, 0.62f, 1.5f);
			float hw = vp.Width / (2f * zoom), hh = vp.Height / (2f * zoom);
			camPos.X = MathHelper.Clamp(camPos.X, hw, WorldW - hw);
			camPos.Y = MathHelper.Clamp(camPos.Y, hh, WorldH - hh);
			Vector2 sh = new Vector2(Rf(-1f, 1f), Rf(-1f, 1f)) * shake * 16f;
			camMatrix = Matrix.CreateTranslation(-camPos.X, -camPos.Y, 0f) *
						Matrix.CreateScale(zoom, zoom, 1f) *
						Matrix.CreateTranslation(vp.Width / 2f + sh.X, vp.Height / 2f + sh.Y, 0f);
			viewMin = camPos - new Vector2(hw, hh);
			viewMax = camPos + new Vector2(hw, hh);
		}

		// =================================================================== DRAWING
		protected override void Draw(GameTime gameTime) {
			GraphicsDevice.Clear(new Color(12, 12, 14));

			sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, null, null, camMatrix);
			DrawWorld();
			sb.End();

			sb.Begin(SpriteSortMode.Deferred, additive, SamplerState.LinearClamp, null, null, null, camMatrix);
			DrawGlows();
			sb.End();

			sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp);
			DrawHud();
			sb.End();

			base.Draw(gameTime);
		}

		void DrawWorld() {
			for (int cy = 0; cy < ChunksY; cy++)
				for (int cx = 0; cx < ChunksX; cx++) {
					float x = cx * ChunkPx, y = cy * ChunkPx;
					if (x + ChunkPx < viewMin.X || x > viewMax.X || y + ChunkPx < viewMin.Y || y > viewMax.Y) continue;
					sb.Draw(chunkTex[cy * ChunksX + cx], new Vector2(x, y), Color.White);
				}

			foreach (Decal d in decals) {
				if (!InView(d.Pos, 40f)) continue;
				float a = MathHelper.Clamp((75f - d.Age) / 20f, 0f, 1f);
				sb.Draw(d.Tex, d.Pos, null, d.Tint * a, d.Angle, new Vector2(d.Tex.Width / 2f, d.Tex.Height / 2f), d.Scale, SpriteEffects.None, 0f);
			}

			for (int i = 0; i < skids.Length; i++) {
				if (skids[i].Alpha <= 0.01f || !InView(skids[i].Pos, 20f)) continue;
				sb.Draw(pixel, skids[i].Pos, null, new Color(8, 8, 8) * skids[i].Alpha, skids[i].Angle,
						new Vector2(0.5f, 0.5f), new Vector2(7f, 2.6f), SpriteEffects.None, 0f);
			}

			foreach (Pickup pk in pickups) {
				if (!pk.Active || !InView(pk.Pos, 30f)) continue;
				float s = 1.5f + 0.15f * (float)Math.Sin(time * 5f);
				sb.Draw(pickupTex, pk.Pos + new Vector2(2f, 3f), null, Color.Black * 0.35f, 0f, new Vector2(8f, 8f), s, SpriteEffects.None, 0f);
				sb.Draw(pickupTex, pk.Pos, null, Color.White, 0f, new Vector2(8f, 8f), s, SpriteEffects.None, 0f);
			}

			Vector2 carOrigin = new Vector2(28f, 14f);
			foreach (Car c in cars) {
				if (!InView(c.Pos, 90f)) continue;
				sb.Draw(c.Tex, c.Pos + new Vector2(4f, 5f), null, Color.Black * 0.35f, c.Angle, carOrigin, 1f, SpriteEffects.None, 0f);
				Color tint = Color.White;
				if (c.Wrecked) tint = new Color(52, 50, 48);
				else tint = Color.Lerp(new Color(110, 100, 95), Color.White, MathHelper.Clamp(c.Health / c.MaxHealth * 2f, 0f, 1f));
				sb.Draw(c.Tex, c.Pos, null, tint, c.Angle, carOrigin, 1f, SpriteEffects.None, 0f);
			}

			Vector2 pedOrigin = new Vector2(8f, 8f);
			foreach (Ped p in peds) {
				if (p.Dead || !InView(p.Pos, 40f)) continue;
				int frame = ((int)p.Phase) & 1;
				Texture2D tex = pedTex[p.IsCop ? 8 : p.Variant][frame];
				sb.Draw(tex, p.Pos + new Vector2(2f, 3f), null, Color.Black * 0.3f, p.Angle, pedOrigin, 1.25f, SpriteEffects.None, 0f);
				sb.Draw(tex, p.Pos, null, Color.White, p.Angle, pedOrigin, 1.25f, SpriteEffects.None, 0f);
			}

			if (player.Mode != PlayerMode.InCar) {
				Texture2D pt;
				Color pc = Color.White;
				if (phase == GamePhase.Wasted) { pt = pedTex[9][0]; pc = new Color(140, 120, 120); }
				else pt = pedTex[9][((int)player.Phase) & 1];
				float ang = phase == GamePhase.Wasted ? player.Angle + 1.2f : player.Angle;
				sb.Draw(pt, player.Pos + new Vector2(2f, 3f), null, Color.Black * 0.3f, ang, pedOrigin, 1.25f, SpriteEffects.None, 0f);
				sb.Draw(pt, player.Pos, null, pc, ang, pedOrigin, 1.25f, SpriteEffects.None, 0f);
			}

			foreach (Particle p in particles) {
				if (p.Additive || !InView(p.Pos, 80f)) continue;
				DrawParticle(p);
			}
		}

		void DrawParticle(Particle p) {
			float t = 1f - p.Life / p.MaxLife;
			Color c = Gfx.Premul(Color.Lerp(p.C0, p.C1, t));
			float size = MathHelper.Lerp(p.S0, p.S1, t);
			sb.Draw(soft, p.Pos, null, c, 0f, new Vector2(16f, 16f), size / 32f, SpriteEffects.None, 0f);
		}

		void DrawGlows() {
			Vector2 softO = new Vector2(16f, 16f);
			foreach (Car c in cars) {
				if (!c.IsPolice || c.Wrecked || !InView(c.Pos, 120f)) continue;
				bool siren = c.HasDriver ? wanted > 0.01f : c.IsPlayerDriven;
				if (!siren) continue;
				bool redOn = ((int)(time * 7f + c.Pos.X * 0.01f)) % 2 == 0;
				Vector2 redPos = c.Pos - c.Right * 6f, bluePos = c.Pos + c.Right * 6f;
				Color rc = new Color(255, 40, 40), bc = new Color(60, 100, 255);
				sb.Draw(soft, redPos, null, rc * (redOn ? 0.7f : 0.12f), 0f, softO, redOn ? 4.2f : 1.6f, SpriteEffects.None, 0f);
				sb.Draw(soft, bluePos, null, bc * (redOn ? 0.12f : 0.7f), 0f, softO, redOn ? 1.6f : 4.2f, SpriteEffects.None, 0f);
				sb.Draw(soft, redOn ? redPos : bluePos, null, Color.White * 0.8f, 0f, softO, 0.7f, SpriteEffects.None, 0f);
			}

			foreach (Bullet b in bullets) {
				if (b.Dead) continue;
				float ang = AngleOf(b.Vel);
				Color tc = b.FromPlayer ? new Color(255, 235, 150) : new Color(255, 130, 60);
				sb.Draw(pixel, b.Pos, null, tc, ang, new Vector2(1f, 0.5f), new Vector2(26f, 2.2f), SpriteEffects.None, 0f);
				sb.Draw(soft, b.Pos, null, tc * 0.6f, 0f, softO, 0.55f, SpriteEffects.None, 0f);
			}

			if (player.MuzzleTimer > 0f && player.Mode == PlayerMode.OnFoot && phase == GamePhase.Playing) {
				Vector2 dir = new Vector2((float)Math.Cos(player.Angle), (float)Math.Sin(player.Angle));
				Vector2 right = new Vector2(-dir.Y, dir.X);
				sb.Draw(muzzleTex, player.Pos + dir * 21f + right * 3.5f, null, Color.White, Rf(0f, 6.28f), new Vector2(12f, 12f), 1.1f, SpriteEffects.None, 0f);
			}
			foreach (Ped p in peds) {
				if (p.Dead || p.MuzzleTimer <= 0f) continue;
				Vector2 dir = new Vector2((float)Math.Cos(p.Angle), (float)Math.Sin(p.Angle));
				sb.Draw(muzzleTex, p.Pos + dir * 20f, null, Color.White, Rf(0f, 6.28f), new Vector2(12f, 12f), 1.0f, SpriteEffects.None, 0f);
			}

			foreach (Particle p in particles) {
				if (!p.Additive || !InView(p.Pos, 200f)) continue;
				DrawParticle(p);
			}
		}

		// ------------------------------------------------------------ HUD helpers
		int TextWidth(string s, int scale) { return Math.Max(0, s.Length * 6 * scale - scale); }

		void DrawText(string s, float x, float y, int scale, Color c) {
			s = s.ToUpperInvariant();
			float cx = x;
			for (int i = 0; i < s.Length; i++) {
				char ch = s[i];
				int idx = ch == ' ' ? -1 : FontChars.IndexOf(ch);
				if (idx >= 0) {
					Rectangle src = new Rectangle(idx * 6, 0, 5, 7);
					sb.Draw(fontTex, new Vector2(cx + scale, y + scale), src, Color.Black * 0.75f, 0f, Vector2.Zero, (float)scale, SpriteEffects.None, 0f);
					sb.Draw(fontTex, new Vector2(cx, y), src, c, 0f, Vector2.Zero, (float)scale, SpriteEffects.None, 0f);
				}
				cx += 6 * scale;
			}
		}

		void FillRect(int x, int y, int w, int h, Color c) { sb.Draw(pixel, new Rectangle(x, y, w, h), c); }

		void DrawBar(int x, int y, int w, int h, float frac, Color fill) {
			frac = MathHelper.Clamp(frac, 0f, 1f);
			FillRect(x - 2, y - 2, w + 4, h + 4, new Color(235, 235, 235));
			FillRect(x, y, w, h, new Color(28, 28, 32));
			int fw = (int)(w * frac);
			FillRect(x, y, fw, h, fill);
			FillRect(x, y, fw, 2, Color.Lerp(fill, Color.White, 0.45f));
		}

		void DrawOutline(int x, int y, int w, int h, Color c) {
			FillRect(x, y, w, 1, c); FillRect(x, y + h - 1, w, 1, c);
			FillRect(x, y, 1, h, c); FillRect(x + w - 1, y, 1, h, c);
		}

		Vector2 MiniPos(Vector2 p, int mx, int my, int mw) {
			return new Vector2(mx + p.X / WorldW * mw, my + p.Y / WorldH * mw);
		}

		void DrawHud() {
			int W = GraphicsDevice.Viewport.Width, H = GraphicsDevice.Viewport.Height;
			if (hurtFlash > 0f) FillRect(0, 0, W, H, new Color(190, 0, 0) * (hurtFlash * 0.7f));

			// ---- top-left: health, cash, car health
			DrawText("HEALTH", 16, 14, 2, new Color(235, 235, 235));
			float hp = player.Health / 100f;
			DrawBar(16, 34, 200, 16, hp, Color.Lerp(new Color(220, 40, 40), new Color(70, 215, 80), hp));
			DrawText("$" + cash.ToString("D6"), 16, 62, 3, new Color(120, 235, 90));
			if (playerCar != null && player.Mode == PlayerMode.InCar) {
				DrawText("CAR", 16, 98, 2, new Color(235, 235, 235));
				float chp = playerCar.Health / playerCar.MaxHealth;
				DrawBar(16, 118, 200, 12, chp, Color.Lerp(new Color(230, 70, 40), new Color(250, 190, 40), chp));
			}

			// ---- top-right: wanted stars + weapon / speed
			int sx = W - 16 - 5 * 36;
			for (int i = 0; i < 5; i++) {
				bool on = i < (int)wanted;
				bool blink = on && starFlash > 0f && ((int)(time * 8f)) % 2 == 0;
				Color col = on ? (blink ? Color.White : new Color(255, 205, 40)) : new Color(60, 60, 68);
				Vector2 pos = new Vector2(sx + i * 36, 14);
				sb.Draw(starTex, pos + new Vector2(2f, 2f), null, Color.Black * 0.6f, 0f, Vector2.Zero, 2.1f, SpriteEffects.None, 0f);
				sb.Draw(starTex, pos, null, col, 0f, Vector2.Zero, 2.1f, SpriteEffects.None, 0f);
			}
			int wx = W - 16 - 190, wy = 64;
			FillRect(wx - 6, wy - 6, 196, 32, new Color(0, 0, 0) * 0.45f);
			FillRect(wx, wy + 4, 18, 5, new Color(170, 170, 178));
			FillRect(wx + 2, wy + 9, 5, 9, new Color(110, 70, 40));
			FillRect(wx + 14, wy + 2, 4, 3, new Color(210, 210, 215));
			DrawText("PISTOL", wx + 28, wy + 2, 2, new Color(235, 235, 235));
			DrawText("INF", wx + 150, wy + 2, 2, new Color(255, 205, 40));
			if (playerCar != null && player.Mode == PlayerMode.InCar) {
				float spd = Math.Abs(playerCar.ForwardSpeed);
				int kmh = (int)(spd * 0.4f);
				string t = kmh + " KM/H";
				DrawText(t, W - 16 - TextWidth(t, 3), 104, 3, new Color(255, 255, 255));
				DrawBar(W - 16 - 190, 136, 190, 10, spd / playerCar.MaxSpeed, new Color(80, 190, 255));
			}

			// ---- minimap (bottom-right)
			int mw = MapW * 4, mx = W - mw - 14, my = H - mw - 14;
			FillRect(mx - 3, my - 3, mw + 6, mw + 6, new Color(8, 8, 10) * 0.9f);
			sb.Draw(miniTex, new Rectangle(mx, my, mw, mw), Color.White * 0.95f);
			Vector2 v0 = MiniPos(viewMin, mx, my, mw), v1 = MiniPos(viewMax, mx, my, mw);
			DrawOutline((int)v0.X, (int)v0.Y, (int)(v1.X - v0.X), (int)(v1.Y - v0.Y), new Color(255, 255, 255) * 0.35f);
			foreach (Pickup pk in pickups)
				if (pk.Active) { Vector2 m = MiniPos(pk.Pos, mx, my, mw); FillRect((int)m.X - 1, (int)m.Y - 1, 3, 3, new Color(255, 90, 90)); }
			foreach (Car c in cars) {
				if (c.Wrecked) continue;
				Vector2 m = MiniPos(c.Pos, mx, my, mw);
				Color dc = new Color(200, 200, 210);
				if (c.IsPolice) dc = (((int)(time * 6f)) % 2 == 0) ? new Color(255, 60, 60) : new Color(80, 120, 255);
				FillRect((int)m.X - 1, (int)m.Y - 1, 3, 3, dc);
			}
			foreach (Ped p in peds)
				if (p.IsCop && !p.Dead) { Vector2 m = MiniPos(p.Pos, mx, my, mw); FillRect((int)m.X - 1, (int)m.Y - 1, 2, 2, new Color(90, 130, 255)); }
			if (((int)(time * 4f)) % 2 == 0 || phase != GamePhase.Playing) {
				Vector2 m = MiniPos(player.Pos, mx, my, mw);
				FillRect((int)m.X - 2, (int)m.Y - 2, 5, 5, new Color(255, 230, 40));
			}

			// ---- floating texts
			foreach (FloatText f in floatTexts) {
				Vector2 sp = Vector2.Transform(f.Pos, camMatrix);
				float a = MathHelper.Clamp(f.Life / 0.5f, 0f, 1f);
				DrawText(f.Text, sp.X - TextWidth(f.Text, 2) / 2f, sp.Y - 30f, 2, f.Color * a);
			}

			// ---- context prompt
			if (phase == GamePhase.Playing) {
				string prompt = null;
				if (player.Mode == PlayerMode.OnFoot) {
					Car c = FindNearestEnterableCar();
					if (c != null)
						prompt = c.HasDriver ? (c.IsPolice ? "PRESS E TO HIJACK POLICE CAR" : "PRESS E TO HIJACK CAR") : "PRESS E TO ENTER CAR";
				}
				else if (player.Mode == PlayerMode.InCar && playerCar != null && Math.Abs(playerCar.ForwardSpeed) < 60f)
					prompt = "PRESS E TO EXIT CAR";
				if (prompt != null) {
					int tw = TextWidth(prompt, 2);
					FillRect(W / 2 - tw / 2 - 10, H - 66, tw + 20, 30, new Color(0, 0, 0) * 0.55f);
					DrawText(prompt, W / 2 - tw / 2, H - 59, 2, new Color(255, 255, 255));
				}
			}

			// ---- help text (first seconds)
			if (helpTimer < 16f && phase == GamePhase.Playing) {
				float a = MathHelper.Clamp((16f - helpTimer) / 2f, 0f, 1f);
				FillRect(10, H - 70, 700, 54, new Color(0, 0, 0) * (0.5f * a));
				DrawText("WASD MOVE / DRIVE   MOUSE AIM   SPACE SHOOT / HANDBRAKE", 18, H - 62, 2, new Color(240, 240, 240) * a);
				DrawText("E OR ENTER  ENTER / EXIT / HIJACK CAR   HEALTH PACKS HEAL", 18, H - 40, 2, new Color(240, 240, 240) * a);
			}

			// ---- crosshair when aiming on foot
			if (phase == GamePhase.Playing && player.Mode == PlayerMode.OnFoot && mouseAimTimer > 0f) {
				int cx = ms.X, cy = ms.Y;
				Color cc = new Color(255, 255, 255) * 0.9f;
				FillRect(cx - 9, cy - 1, 6, 2, cc); FillRect(cx + 4, cy - 1, 6, 2, cc);
				FillRect(cx - 1, cy - 9, 2, 6, cc); FillRect(cx - 1, cy + 4, 2, 6, cc);
			}

			// ---- WASTED overlay
			if (phase == GamePhase.Wasted) {
				float a = MathHelper.Clamp(deathTimer * 1.2f, 0f, 1f);
				FillRect(0, 0, W, H, new Color(70, 0, 0) * (0.5f * a));
				string s = "WASTED";
				int sc = 14;
				DrawText(s, (W - TextWidth(s, sc)) / 2, H / 2 - 90, sc, new Color(225, 30, 30) * a);
				string s2 = "PRESS R TO RESTART";
				DrawText(s2, (W - TextWidth(s2, 3)) / 2, H / 2 + 40, 3, new Color(240, 240, 240) * a);
				string s3 = "CASH $" + cash.ToString("D6");
				DrawText(s3, (W - TextWidth(s3, 2)) / 2, H / 2 + 80, 2, new Color(120, 235, 90) * a);
			}
		}
	}
}