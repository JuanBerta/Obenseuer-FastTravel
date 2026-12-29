using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace FastTravelMod
{
	/// <summary>
	/// The map as the mod sees it: every door of every place, where it leads, and where it stands. A trip is the
	/// shortest walk through those doors: metres walked inside each place plus a fixed cost for each door.
	/// </summary>
	internal static class Routes
	{
		private struct Door { public string scene, to; public float x, z; }
		internal struct Info { public string name, group; public bool outdoor; }
		internal struct Poi { public string name, group, scene; public float x, z, y; public bool hasY; public bool hasPoint; public bool hasLook; public float rotX, rotY; public string via; }

		private static readonly List<Door> doors = new List<Door>();
		private static readonly Dictionary<string, List<int>> byScene = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
		private static readonly Dictionary<string, Info> infos = new Dictionary<string, Info>(StringComparer.OrdinalIgnoreCase);
		private static readonly List<string> sceneOrder = new List<string>();
		private static readonly List<Poi> pois = new List<Poi>();
		private static bool built;

		internal struct Trip { public bool found; public float minutes, metres; public int doors; public string lastFrom; public float endX, endZ; }

		private static void Build()
		{
			if (built) return;
			built = true;
			foreach (string line in PlacesData.Names.Split('\n'))
			{
				string[] p = line.Split('|');
				if (p.Length < 4) continue;
				if (!infos.ContainsKey(p[0])) sceneOrder.Add(p[0]);
				infos[p[0]] = new Info { name = p[1], group = string.IsNullOrEmpty(p[2]) ? "Elsewhere" : p[2], outdoor = p[3] == "1" };
			}
			foreach (string line in PlacesData.Doors.Split('\n'))
			{
				string[] p = line.Split('|');
				if (p.Length < 4) continue;
				AddDoor(p[0], p[3], float.Parse(p[1], CultureInfo.InvariantCulture), float.Parse(p[2], CultureInfo.InvariantCulture));
			}
			foreach (string line in PlacesData.Pois.Split('\n'))
			{
				string[] p = line.Split('|');
				if (p.Length < 5) continue;
				bool spot = p[3] != "-";
				var poi = new Poi { name = p[0], group = p[1], scene = p[2], hasPoint = spot,
					x = spot ? float.Parse(p[3], CultureInfo.InvariantCulture) : 0f, z = spot ? float.Parse(p[4], CultureInfo.InvariantCulture) : 0f,
					// Optional 6th field, for spots out in a street: the floor height (with x, z), or the place whose door you arrive beside.
					hasY = spot && p.Length > 5, y = spot && p.Length > 5 ? float.Parse(p[5], CultureInfo.InvariantCulture) : 0f,
					via = !spot && p.Length > 5 ? p[5] : null };
				// Optional 7th and 8th fields: which way to face on arrival (same two angles a waypoint saves).
				if (spot && p.Length > 7)
				{
					poi.hasLook = true;
					poi.rotX = float.Parse(p[6], CultureInfo.InvariantCulture);
					poi.rotY = float.Parse(p[7], CultureInfo.InvariantCulture);
				}
				pois.Add(poi);
			}
		}

		private static void AddDoor(string scene, string to, float x, float z)
		{
			doors.Add(new Door { scene = scene, to = to, x = x, z = z });
			List<int> list;
			if (!byScene.TryGetValue(scene, out list)) byScene[scene] = list = new List<int>();
			list.Add(doors.Count - 1);
		}

		/// <summary>Doors seen in the game that the built-in map doesn't have (a new update, a modded place).</summary>
		internal static void Learn(string scene, string to, Vector3 pos)
		{
			Build();
			if (string.IsNullOrEmpty(scene) || string.IsNullOrEmpty(to)) return;
			List<int> list;
			if (byScene.TryGetValue(scene, out list))
				foreach (int i in list)
					if (string.Equals(doors[i].to, to, StringComparison.OrdinalIgnoreCase)) return;
			AddDoor(scene, to, pos.x, pos.z);
		}

		/// <summary>Points of interest: named spots on the map, each in one place.</summary>
		internal static List<Poi> AllPois()
		{
			Build();
			return pois;
		}

		/// <summary>Every place in the map data, visited or not.</summary>
		internal static List<string> AllScenes()
		{
			Build();
			return sceneOrder;
		}

		internal static Info InfoFor(string scene)
		{
			Build();
			Info i;
			if (infos.TryGetValue(scene, out i)) return i;
			return new Info { name = Pretty(scene), group = GuessGroup(scene), outdoor = scene.StartsWith("Open Sewer", StringComparison.OrdinalIgnoreCase) };
		}

		private static string Pretty(string scene)
		{
			string s = scene;
			foreach (string pre in new[] { "Interior Bazaar ", "Interior Tenement ", "Interior Mines ", "Interior Player ", "Interior ", "Open Sewer " })
				if (s.StartsWith(pre, StringComparison.OrdinalIgnoreCase)) { s = s.Substring(pre.Length); break; }
			return s.Replace('_', ' ');
		}

		private static string GuessGroup(string scene)
		{
			if (scene.IndexOf("Bazaar", StringComparison.OrdinalIgnoreCase) >= 0) return "Bazaar";
			if (scene.IndexOf("Mine", StringComparison.OrdinalIgnoreCase) >= 0) return "Mines";
			if (scene.IndexOf("Tenement", StringComparison.OrdinalIgnoreCase) >= 0) return "Tenement";
			return "Elsewhere";
		}

		/// <summary>Quickest walk from a spot in one place to anywhere inside another, in game minutes.</summary>
		internal static Trip Find(string fromScene, Vector3 from, string toScene, float minutesPerMetre, float minutesPerDoor)
		{
			Build();
			var trip = new Trip();
			List<int> start;
			if (!byScene.TryGetValue(fromScene, out start) || start.Count == 0) return trip;
			int n = doors.Count;
			var cost = new float[n];
			var metres = new float[n];
			var hops = new int[n];
			var prev = new int[n];
			var done = new bool[n];
			for (int i = 0; i < n; i++) { cost[i] = float.MaxValue; prev[i] = -1; }
			bool known = from != Vector3.zero;
			foreach (int i in start)
			{
				metres[i] = known ? Flat(doors[i].x - from.x, doors[i].z - from.z) : 0f;
				cost[i] = metres[i] * minutesPerMetre;
			}
			while (true)
			{
				int best = -1;
				float bc = float.MaxValue;
				for (int i = 0; i < n; i++)
					if (!done[i] && cost[i] < bc) { bc = cost[i]; best = i; }
				if (best < 0) return trip;
				done[best] = true;
				Door d = doors[best];
				if (string.Equals(d.scene, toScene, StringComparison.OrdinalIgnoreCase))
				{
					trip.found = true;
					trip.endX = d.x;
					trip.endZ = d.z;
					trip.minutes = bc;
					trip.metres = metres[best];
					trip.doors = hops[best];
					trip.lastFrom = prev[best] >= 0 && !string.Equals(doors[prev[best]].scene, toScene, StringComparison.OrdinalIgnoreCase) ? doors[prev[best]].scene : null;
					return trip;
				}
				// Through the door: you come out by the door that leads back, or by any door of that place if none does.
				List<int> there;
				if (byScene.TryGetValue(d.to, out there))
				{
					bool back = false;
					foreach (int j in there)
						if (string.Equals(doors[j].to, d.scene, StringComparison.OrdinalIgnoreCase)) { back = true; break; }
					foreach (int j in there)
					{
						if (done[j] || (back && !string.Equals(doors[j].to, d.scene, StringComparison.OrdinalIgnoreCase))) continue;
						float c = bc + minutesPerDoor;
						if (c < cost[j]) { cost[j] = c; metres[j] = metres[best]; hops[j] = hops[best] + 1; prev[j] = best; }
					}
				}
				// Walk to the other doors of the same place.
				foreach (int j in byScene[d.scene])
				{
					if (done[j]) continue;
					float m = Flat(doors[j].x - d.x, doors[j].z - d.z);
					float c = bc + m * minutesPerMetre;
					if (c < cost[j]) { cost[j] = c; metres[j] = metres[best] + m; hops[j] = hops[best]; prev[j] = best; }
				}
			}
		}

		private static float Flat(float dx, float dz) { return Mathf.Sqrt(dx * dx + dz * dz); }
	}
}
