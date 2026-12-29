using System;
using System.Collections.Generic;
using BepInEx;
using System.Reflection;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.Mono;
using BepInEx.Unity.Mono.Configuration;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FastTravelMod
{
	/// <summary>
	/// Fast Travel: pick any place you've already been, and the hours it would take to walk there pass while you
	/// do. Time is worked out from the real map: metres walked inside each place plus a few minutes per door.
	/// </summary>
	[BepInPlugin(Guid, "Obenseuer Fast Travel", Version)]
	public class FastTravelPlugin : BaseUnityPlugin
	{
		public const string Guid = "com.juanberta.obenseuer.fasttravel";
		public const string Version = "1.0.25";

		internal static ManualLogSource Log;
		internal static ConfigEntry<KeyboardShortcut> OpenKey;
		internal static ConfigEntry<float> MinutesPer100Metres, MinutesPerDoor, MinimumMinutes;
		internal static ConfigEntry<bool> CheckNeeds, ShowUnvisited, HideArrival;
		internal static ConfigEntry<string> FrontDoors;
		internal static FastTravelPlugin Instance;

		private string trackedScene;
		private float trackAt;
		private string lastRemembered;

		private void Awake()
		{
			Instance = this;
			Log = Logger;
			OpenKey = Config.Bind("General", "OpenKey", new KeyboardShortcut(KeyCode.F5),
				"Opens the list of places you can travel to. F5 isn't used by the game or the other Obenseuer mods.");
			MinutesPer100Metres = Config.Bind("Time", "MinutesPer100Metres", 30f,
				new ConfigDescription("Game minutes that pass for every 100 metres of the walk.", new AcceptableValueRange<float>(0f, 600f)));
			MinutesPerDoor = Config.Bind("Time", "MinutesPerDoor", 10f,
				new ConfigDescription("Game minutes added for every door, stair or gate the walk goes through.", new AcceptableValueRange<float>(0f, 240f)));
			MinimumMinutes = Config.Bind("Time", "MinimumMinutes", 20f,
				new ConfigDescription("No trip takes less than this many game minutes.", new AcceptableValueRange<float>(0f, 600f)));
			// Off by default. The key has a new name because versions up to 1.0.21 wrote "true" into everyone's config file.
			ShowUnvisited = Config.Bind("General", "ListUnvisitedPlaces", false,
				"List every place in the map, not only the ones you've entered. Places you haven't been to start at their default spawn point, and the walk is worked out from the map's doors.");
			CheckNeeds = Config.Bind("Time", "CheckNeeds", true,
				"Refuse to travel when you couldn't wait that long anyway (too hungry, thirsty, bleeding...), like the game's own waiting.");

			HideArrival = Config.Bind("Arrival", "BlackScreenUntilPlaced", true,
				"The screen fades to black when you travel to another place and fades back in once you are in place (for a waypoint, once you stand on it), so you never see the entrance the game loads you at first. Turn off to skip the fade.");
			FrontDoors = Config.Bind("Arrival", "FrontDoors", "Interior Tenement B=Open Sewer Tenement",
				"When you travel to a whole place (not a waypoint), arrive through this door if you have used it before: Place=the place the door leads to, separated by ;. Tenement B comes in from the Open Sewer street instead of the mine tunnels.");

			var harmony = new Harmony(Guid);
			MethodInfo pauseKey = AccessTools.Method(typeof(InputManager), "GetKeyDown", new[] { typeof(string) });
			if (pauseKey != null) harmony.Patch(pauseKey, postfix: new HarmonyMethod(typeof(FastTravelPlugin), nameof(PauseKeyGuard)));
			SearchMute.Patch(harmony);
			SaveKeeper.Init(harmony);
			gameObject.AddComponent<TravelWindow>();
			Logger.LogInfo("Obenseuer Fast Travel " + Version + " loaded. Open key: " + OpenKey.Value);
		}

		private static int swallowedFrame = -1;

		/// <summary>
		/// While the Where to? list is open, the pause key closes it instead of opening the pause menu. Every read of the
		/// key that frame gets the same answer, so the game's several checks can't pause it after the list closed.
		/// </summary>
		private static void PauseKeyGuard(string key, ref bool __result)
		{
			if (key != "Pause Menu" || !__result) return;
			// Typing in the search box: Escape only leaves the box; the next Escape closes the list.
			// Naming a waypoint: Escape cancels the name only.
				if (TravelWindow.CancelNamingFromKey()) { swallowedFrame = Time.frameCount; __result = false; return; }
				if (TravelWindow.IsShowing && TravelWindow.Typing) { TravelWindow.UnfocusFromKey(); swallowedFrame = Time.frameCount; __result = false; return; }
			if (TravelWindow.IsShowing) { TravelWindow.CloseFromKey(); swallowedFrame = Time.frameCount; }
			else if (swallowedFrame != Time.frameCount) return;
			__result = false;
		}

		private void OnGUI() { Traveller.DrawCover(); }

		private void Update()
		{
			SaveKeeper.Tick();
			Track();
			Traveller.Tick();
			if (OpenKey.Value.IsDown()) { Log.LogInfo("F5 pressed."); TravelWindow.Toggle(); }
		}

		internal static void Notify(string title, string text)
		{
			Log.LogInfo(title + ": " + text);
			try { if (Notifications.instance != null) Notifications.instance.CreateNotification(title, text); }
			catch (Exception) { }
		}

		internal static string CurrentScene()
		{
			return SceneManager.GetActiveScene().name;
		}

		internal static bool InGame()
		{
			string s = CurrentScene();
			return !string.IsNullOrEmpty(s) && s != "Main Menu" && PlayerStats.instance != null && PlayerLevelEntrypoints.instance != null;
		}

		/// <summary>Remember each place once you're standing in it.</summary>
		private void Track()
		{
			if (!InGame() || Changelevel.ChangeLevelActive) { trackedScene = null; trackAt = 0f; return; }
			string scene = CurrentScene();
			if (scene == trackedScene) return;
			if (trackAt == 0f) { trackAt = Time.unscaledTime + 1.5f; return; }
			if (Time.unscaledTime < trackAt) return;
			trackAt = 0f;
			trackedScene = scene;
			string from = lastRemembered;
			lastRemembered = scene;
			try { Remember(scene, from); }
			catch (Exception e) { Log.LogWarning("Couldn't record " + scene + ": " + e.Message); }
		}

		private static void Remember(string scene, string from)
		{
			var valid = new HashSet<string>(StringComparer.Ordinal);
			string fallback = null;
			foreach (var e in PlayerLevelEntrypoints.instance.Entrypoints)
			{
				if (e == null || e.Location == null || string.IsNullOrEmpty(e.Name) || e.Name == "UnderMapDrop") continue;
				valid.Add(e.Name);
				if (fallback == null && !e.dontUseAsDefaultSpawn) fallback = e.Name;
			}
			if (valid.Count == 0) return;
			bool isNew = Visited.Get(scene, false) == null;
			// A place counts once you really got into it through its door (or it is where the save picked up).
			// Scripted moves and story scenes don't count.
			if (isNew && from != null && !string.Equals(Changelevel.entrypointScene, scene, StringComparison.OrdinalIgnoreCase)) return;
			Place p = Visited.Get(scene, true);

			foreach (Changelevel door in UnityEngine.Object.FindObjectsByType<Changelevel>(FindObjectsSortMode.None))
			{
				if (door == null || string.IsNullOrEmpty(door.OtherLevel)) continue;
				Routes.Learn(scene, door.OtherLevel, door.transform.position);
				// a first guess only; the real arrival below replaces it
				if (door.ThisEntrypoint != null && valid.Contains(door.ThisEntrypoint.Name) && !p.doorEntries.ContainsKey(door.OtherLevel))
					p.doorEntries[door.OtherLevel] = door.ThisEntrypoint.Name;
			}
			// Arriving by fast travel is not walking through a door, so it must not mark one as used.
			bool byMod = Traveller.TakeArrival(scene);
			// The spot you really came in by from the last place is the one to use again (the floor-1 door, not the basement).
			if (!byMod && !string.IsNullOrEmpty(from) && !string.Equals(from, scene, StringComparison.OrdinalIgnoreCase)
				&& string.Equals(Changelevel.entrypointScene, scene, StringComparison.OrdinalIgnoreCase)
				&& valid.Contains(Changelevel.entrypointNameExit ?? ""))
			{
				p.doorEntries[from] = Changelevel.entrypointNameExit;
				p.used.Add(Changelevel.entrypointNameExit);
			}
			foreach (string k in new List<string>(p.doorEntries.Keys))
				if (!valid.Contains(p.doorEntries[k])) p.doorEntries.Remove(k);

			if (!valid.Contains(p.entry ?? "")) p.entry = "";
			if (p.entry.Length == 0 && string.Equals(Changelevel.entrypointScene, scene, StringComparison.OrdinalIgnoreCase)
				&& valid.Contains(Changelevel.entrypointNameExit ?? "")) p.entry = Changelevel.entrypointNameExit;
			if (p.entry.Length == 0) p.entry = fallback ?? "";
			if (p.entry.Length == 0) foreach (string v in valid) { p.entry = v; break; }
			if (isNew) Log.LogInfo("New place to travel to: " + Routes.InfoFor(scene).name + " (" + scene + "), arriving at '" + p.entry + "'.");
		}
	}
}
