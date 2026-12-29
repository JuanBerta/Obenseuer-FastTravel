using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FastTravelMod
{
	/// <summary>A place you've been: where you can arrive in it, and which arrival spot goes with which door.</summary>
	internal class Place
	{
		public string scene;
		public string entry = "";
		public readonly Dictionary<string, string> doorEntries = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		// Arrival spots you have really walked in through. doorEntries also holds guesses for doors never used
		// (they may be locked), so a trip may only pick a door spot that is in here.
		public readonly HashSet<string> used = new HashSet<string>(StringComparer.Ordinal);
	}

	/// <summary>Every place this character has entered. Kept in the save.</summary>
	internal static class Visited
	{
		internal const string Version = "#v2";

		internal static readonly Dictionary<string, Place> Places = new Dictionary<string, Place>(StringComparer.OrdinalIgnoreCase);

		internal static Place Get(string scene, bool create)
		{
			Place p;
			if (!Places.TryGetValue(scene, out p) && create) Places[scene] = p = new Place { scene = scene };
			return p;
		}

		internal static void Clear() { Places.Clear(); }

		// One place per line: scene \t entry \t to=entry;to=entry \t used;used
		internal static string Serialize()
		{
			var sb = new StringBuilder();
			sb.Append(Version).Append('\n');
			foreach (Place p in Places.Values)
			{
				sb.Append(Clean(p.scene)).Append('\t').Append(Clean(p.entry)).Append('\t');
				bool first = true;
				foreach (var kv in p.doorEntries)
				{
					if (!first) sb.Append(';');
					first = false;
					sb.Append(Clean(kv.Key)).Append('=').Append(Clean(kv.Value));
				}
				sb.Append('\t');
				first = true;
				foreach (string u in p.used)
				{
					if (!first) sb.Append(';');
					first = false;
					sb.Append(Clean(u));
				}
				sb.Append('\n');
			}
			return sb.ToString();
		}

		internal static void Deserialize(string data)
		{
			Places.Clear();
			if (string.IsNullOrEmpty(data)) return;
			foreach (string line in data.Split('\n'))
			{
				string[] f = line.Split('\t');
				if (f.Length < 2 || f[0].Length == 0) continue;
				Place p = Get(f[0], true);
				p.entry = f[1];
				if (f.Length > 2)
					foreach (string pair in f[2].Split(';'))
					{
						int eq = pair.IndexOf('=');
						if (eq > 0) p.doorEntries[pair.Substring(0, eq)] = pair.Substring(eq + 1);
					}
				// Saves made before 1.0.24 have no 4th part: no door counts as used until you walk through it.
				if (f.Length > 3)
					foreach (string u in f[3].Split(';'))
						if (u.Length > 0) p.used.Add(u);
			}
		}

		private static string Clean(string s) { return (s ?? "").Replace('\t', ' ').Replace('\n', ' ').Replace(';', ',').Replace('=', '-'); }
	}

	/// <summary>The save object: an empty, global Storage, like the game's own objects that live across scenes.</summary>
	public class TravelSave : Storage
	{
		public string places = "";
		public string waypoints = "";
		public string ownerCharacter = "";
		[NonSerialized] public bool loadedFromSave;

		public void Setup()
		{
			GUID = "FastTravel_Places";
			global = true;
			title = "Fast Travel";
			storageSlots = new StorageSlot[0];
			Slots = new SlotController[0];
			spawnSettings = new SpawnSettings();
			FieldInfo startItems = typeof(Storage).GetField("startItems", BindingFlags.NonPublic | BindingFlags.Instance);
			if (startItems != null) startItems.SetValue(this, new ItemStack[0]);
			FieldInfo startDone = typeof(Storage).GetField("startDone", BindingFlags.NonPublic | BindingFlags.Instance);
			if (startDone != null) startDone.SetValue(this, true);
			initialized = true;
		}

		public override bool OnSavingGameSpecial()
		{
			storageSlots = new StorageSlot[0];
			places = Visited.Serialize();
				waypoints = Waypoints.Serialize();
			if (string.IsNullOrEmpty(ownerCharacter)) ownerCharacter = SaveKeeper.CurrentCharacter() ?? "";
			return SaveController.SerializeData(this, global);
		}

		public override bool OnLoadingGameSpecial()
		{
			bool ok = SaveController.DeSerializeData(this, global);
			storageSlots = new StorageSlot[0];
			Slots = new SlotController[0];
			// Saves from before this version held places that were never really entered: they start over.
			if (ok && (places ?? "").StartsWith(Visited.Version, StringComparison.Ordinal)) { Visited.Deserialize(places); Waypoints.Deserialize(waypoints); }
			else if (ok) { Visited.Clear(); Waypoints.Clear(); }
			else { Visited.Clear(); Waypoints.Clear(); places = ""; waypoints = ""; ownerCharacter = SaveKeeper.CurrentCharacter() ?? ""; }
			loadedFromSave = true;
			return ok;
		}
	}

	internal static class SaveKeeper
	{
		private static TravelSave save;
		private static float nextOwnerCheck;

		internal static void Init(Harmony harmony)
		{
			SceneManager.sceneLoaded += (s, m) => Ensure();
			MethodInfo m2 = AccessTools.Method(typeof(SaveController), "ExecuteDontDestroyOnLoadSaveLoadFunctions");
			if (m2 != null) harmony.Patch(m2, prefix: new HarmonyMethod(typeof(SaveKeeper), nameof(BeforeSaveLoad)));
			Ensure();
		}

		private static void BeforeSaveLoad()
		{
			Ensure();
			if (save != null && !save.gameObject.activeSelf) save.gameObject.SetActive(true);
		}

		internal static void Ensure()
		{
			if (save == null)
			{
				var go = new GameObject("FastTravel_Save");
				go.SetActive(false);
				save = go.AddComponent<TravelSave>();
				save.Setup();
				UnityEngine.Object.DontDestroyOnLoad(go);
				SaveController.DontDestroyOnLoadObjects.Add(go);
			}
			if (!save.gameObject.activeSelf && Inventory.instance != null) save.gameObject.SetActive(true);
		}

		/// <summary>A new character (a new game, not a loaded save) starts with no places.</summary>
		internal static void Tick()
		{
			if (Time.unscaledTime < nextOwnerCheck) return;
			nextOwnerCheck = Time.unscaledTime + 1f;
			Ensure();
			if (save == null) return;
			if (PlayerStats.instance == null || SceneManager.GetActiveScene().name == "Main Menu") { save.loadedFromSave = false; return; }
			if (GameIsLoading()) return;
			string current = CurrentCharacter();
			if (string.IsNullOrEmpty(current) || NormalizeCharacter(save.ownerCharacter) == current) return;
			if (save.loadedFromSave) { save.ownerCharacter = current; return; }
			Visited.Clear();
			save.places = "";
				Waypoints.Clear();
				save.waypoints = "";
			save.ownerCharacter = current;
		}

		internal static string CurrentCharacter()
		{
			try { return NormalizeCharacter(Traverse.Create(typeof(SaveController)).Field("CharacterName").GetValue<string>()); }
			catch (Exception) { return null; }
		}

		private static string NormalizeCharacter(string name)
		{
			if (string.IsNullOrEmpty(name)) return name;
			name = name.Replace('\\', '/').TrimEnd('/');
			int slash = name.LastIndexOf('/');
			return slash >= 0 ? name.Substring(slash + 1) : name;
		}

		internal static bool GameIsLoading()
		{
			try { return SaveController.instance != null && Traverse.Create(SaveController.instance).Property("Loading").GetValue<bool>(); }
			catch (Exception) { return false; }
		}
	}
}
