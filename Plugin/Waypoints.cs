using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace FastTravelMod
{
	/// <summary>A problem the player can read on screen (a bad name, too many waypoints...).</summary>
	internal class WaypointException : Exception
	{
		internal WaypointException(string message) : base(message) { }
	}

	/// <summary>A spot you marked yourself, with a name, and the way you were looking there. Kept in the save.</summary>
	internal struct Waypoint
	{
		public string scene, name;
		public float x, z, y;
			public bool hasY;
		public bool hasLook;
		public float rotX, rotY;
	}

	internal static class Waypoints
	{
		// #wp3 adds the height (y). #wp2 adds the look (rotX, rotY). Older #wp1/#wp2 lines still load, without the missing parts.
		internal const string Version = "#wp3";
		internal const int MaxNameLength = 40;
		internal const int MaxWaypoints = 100;

		private static readonly List<Waypoint> all = new List<Waypoint>();

		internal static int Count { get { return all.Count; } }

		/// <summary>Adds a waypoint at a spot in a scene. Throws WaypointException with a message for the player.</summary>
		internal static void Add(string scene, string name, float x, float z, float y, bool hasLook, float rotX, float rotY)
		{
			if (string.IsNullOrEmpty(scene)) throw new WaypointException("Not in a game scene.");
			string clean = (name ?? "").Trim();
			if (clean.Length == 0) throw new WaypointException("Give the waypoint a name.");
			if (clean.Length > MaxNameLength) throw new WaypointException("The name is too long (" + MaxNameLength + " characters at most).");
			if (clean.IndexOf('\t') >= 0 || clean.IndexOf('\n') >= 0 || clean.IndexOf('\r') >= 0)
				throw new WaypointException("The name can't contain tabs or line breaks.");
			if (float.IsNaN(x) || float.IsInfinity(x) || float.IsNaN(z) || float.IsInfinity(z) || float.IsNaN(y) || float.IsInfinity(y))
				throw new WaypointException("Can't find your position right now.");
			if (all.Count >= MaxWaypoints) throw new WaypointException("You already have " + MaxWaypoints + " waypoints.");
			foreach (Waypoint w in all)
				if (string.Equals(w.scene, scene, StringComparison.OrdinalIgnoreCase) && string.Equals(w.name, clean, StringComparison.OrdinalIgnoreCase))
					throw new WaypointException("There's already a waypoint called '" + clean + "' here.");
			all.Add(new Waypoint { scene = scene, name = clean, x = x, z = z, y = y, hasY = true, hasLook = hasLook, rotX = rotX, rotY = rotY });
		}

		/// <summary>Deletes the waypoint with this scene and name. Throws WaypointException if it isn't there.</summary>
		internal static void Remove(string scene, string name)
		{
			for (int i = 0; i < all.Count; i++)
			{
				if (string.Equals(all[i].scene, scene, StringComparison.OrdinalIgnoreCase) && string.Equals(all[i].name, name, StringComparison.OrdinalIgnoreCase))
				{
					all.RemoveAt(i);
					return;
				}
			}
			throw new WaypointException("That waypoint is already gone.");
		}

		internal static void Clear() { all.Clear(); }

		/// <summary>The waypoints as places in the travel list (one per waypoint).</summary>
		internal static List<Routes.Poi> AsPois()
		{
			var list = new List<Routes.Poi>(all.Count);
			foreach (Waypoint w in all)
				list.Add(new Routes.Poi { name = w.name, group = "Waypoints", scene = w.scene, x = w.x, z = w.z, y = w.y, hasY = w.hasY, hasPoint = true,
					hasLook = w.hasLook, rotX = w.rotX, rotY = w.rotY });
			return list;
		}

		// One waypoint per line: scene \t x \t z \t y(or -) \t hasLook(1/0) \t rotX \t rotY \t name
		internal static string Serialize()
		{
			var sb = new StringBuilder();
			sb.Append(Version).Append('\n');
			foreach (Waypoint w in all)
			{
				sb.Append(w.scene.Replace('\t', ' ').Replace('\n', ' ')).Append('\t');
				sb.Append(w.x.ToString("R", CultureInfo.InvariantCulture)).Append('\t');
				sb.Append(w.z.ToString("R", CultureInfo.InvariantCulture)).Append('\t');
				sb.Append(w.hasY ? w.y.ToString("R", CultureInfo.InvariantCulture) : "-").Append('\t');
				sb.Append(w.hasLook ? "1" : "0").Append('\t');
				sb.Append(w.rotX.ToString("R", CultureInfo.InvariantCulture)).Append('\t');
				sb.Append(w.rotY.ToString("R", CultureInfo.InvariantCulture)).Append('\t');
				sb.Append(w.name.Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ')).Append('\n');
			}
			return sb.ToString();
		}

		internal static void Deserialize(string data)
		{
			all.Clear();
			if (string.IsNullOrEmpty(data)) return;
			bool v3 = data.StartsWith(Version, StringComparison.Ordinal);
			bool v2 = data.StartsWith("#wp2", StringComparison.Ordinal);
			bool v1 = data.StartsWith("#wp1", StringComparison.Ordinal);
			if (!v1 && !v2 && !v3) return;
			foreach (string line in data.Split('\n'))
			{
				try
				{
					string[] f = line.Split('\t');
					if (v1)
					{
						// scene, x, z, name
						if (f.Length != 4 || f[0].Length == 0 || f[3].Trim().Length == 0) continue;
						float x1, z1;
						if (!float.TryParse(f[1], NumberStyles.Float, CultureInfo.InvariantCulture, out x1)) continue;
						if (!float.TryParse(f[2], NumberStyles.Float, CultureInfo.InvariantCulture, out z1)) continue;
						all.Add(new Waypoint { scene = f[0], x = x1, z = z1, name = f[3].Trim() });
						continue;
					}
					if (v3)
						{
							// scene, x, z, y or -, hasLook, rotX, rotY, name
							if (f.Length != 8 || f[0].Length == 0 || f[7].Trim().Length == 0) continue;
							float x3, z3, y3 = 0f, rx3, ry3;
							bool hasY3 = f[3] != "-";
							if (!float.TryParse(f[1], NumberStyles.Float, CultureInfo.InvariantCulture, out x3)) continue;
							if (!float.TryParse(f[2], NumberStyles.Float, CultureInfo.InvariantCulture, out z3)) continue;
							if (hasY3 && !float.TryParse(f[3], NumberStyles.Float, CultureInfo.InvariantCulture, out y3)) continue;
							if (!float.TryParse(f[5], NumberStyles.Float, CultureInfo.InvariantCulture, out rx3)) continue;
							if (!float.TryParse(f[6], NumberStyles.Float, CultureInfo.InvariantCulture, out ry3)) continue;
							all.Add(new Waypoint { scene = f[0], x = x3, z = z3, y = y3, hasY = hasY3, hasLook = f[4] == "1", rotX = rx3, rotY = ry3, name = f[7].Trim() });
							continue;
						}
						if (f.Length != 7 || f[0].Length == 0 || f[6].Trim().Length == 0) continue;
					float x, z, rx, ry;
					if (!float.TryParse(f[1], NumberStyles.Float, CultureInfo.InvariantCulture, out x)) continue;
					if (!float.TryParse(f[2], NumberStyles.Float, CultureInfo.InvariantCulture, out z)) continue;
					if (!float.TryParse(f[4], NumberStyles.Float, CultureInfo.InvariantCulture, out rx)) continue;
					if (!float.TryParse(f[5], NumberStyles.Float, CultureInfo.InvariantCulture, out ry)) continue;
					all.Add(new Waypoint { scene = f[0], x = x, z = z, hasLook = f[3] == "1", rotX = rx, rotY = ry, name = f[6].Trim() });
				}
				catch (Exception e)
				{
					FastTravelPlugin.Log.LogWarning("Skipped a waypoint line that couldn't be read: " + e.Message);
				}
			}
		}
	}
}
