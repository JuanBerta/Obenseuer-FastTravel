using System;
using BehaviorDesigner.Runtime.Tasks.Movement;
using UnityEngine;

namespace FastTravelMod
{
	/// <summary>Works out trips and makes them: the hours pass with the game's own waiting, then you change place.</summary>
	internal static class Traveller
	{
		internal struct Plan { public string scene, entry, name; public int minutes, doors; public float metres; public bool ok; public bool point; public float x, z, y; public bool hasY; public string group, key; public bool hasLook; public float rotX, rotY; }

		private static Plan pending;
		private static bool travelling;
		private static string travelledTo;   // scene the last trip loaded, until the tracker has seen it
		private static float startedAt;

		// After arriving at a point of interest, we stand you on it once the place has loaded.
		private static bool awaitingPoint, awaitIsPoint;
		private static string awaitScene;
		private static float awaitX, awaitZ, awaitY, awaitFrom, awaitUntil;
		private static bool awaitHasY;
		// The game finishes loading a place after it is "ready" and may move you to the entrance then: wait for you to stand still
		// for a moment before placing, and for a few seconds after, put you back if the game moves you away.
		private static Vector3 settlePos;
		private static float settleSince;
		private static bool verifying;
		private static float verifyUntil;
		private static Vector3 verifyLast;
		private static bool awaitLook;
		private static float awaitRotX, awaitRotY;

		/// <summary>True (once) if you are in this scene because a trip put you there.</summary>
		internal static bool TakeArrival(string scene)
		{
			bool yes = string.Equals(travelledTo, scene, StringComparison.OrdinalIgnoreCase);
			travelledTo = null;
			return yes;
		}

		internal static Vector3 PlayerPosition()
		{
			try { if (PlayerLocator.instance != null) return PlayerLocator.instance.transform.position; } catch (Exception) { }
			if (Camera.main != null) return Camera.main.transform.position;
			return Vector3.zero;
		}

		internal static Plan PlanTo(string scene, Vector3 from)
		{
			var plan = new Plan { scene = scene, name = Routes.InfoFor(scene).name, group = Routes.InfoFor(scene).group, key = scene };
			Place p = Visited.Get(scene, false);
			bool known = p != null && !string.IsNullOrEmpty(p.entry);
			// a place you haven't entered: only if the option lists them; the game picks the spawn point
			if (!known && !FastTravelPlugin.ShowUnvisited.Value) return plan;
			Routes.Trip t = Routes.Find(FastTravelPlugin.CurrentScene(), from, scene,
				FastTravelPlugin.MinutesPer100Metres.Value / 100f, FastTravelPlugin.MinutesPerDoor.Value);
			if (!t.found)
			{
				// Not on the map (a place the mod doesn't know the doors of): charge a long walk.
				t.minutes = FastTravelPlugin.MinutesPer100Metres.Value * 2f + FastTravelPlugin.MinutesPerDoor.Value * 3f;
				t.doors = 3;
			}
			plan.ok = true;
			plan.doors = t.doors;
			plan.metres = t.metres;
			float minutes = Mathf.Max(FastTravelPlugin.MinimumMinutes.Value, t.minutes);
			plan.minutes = Mathf.Max(5, Mathf.RoundToInt(minutes / 5f) * 5);
			string byDoor;
			if (!known) plan.entry = "NONE";
			else if (FrontDoor(scene, p, out byDoor)) plan.entry = byDoor;
			else plan.entry = UsedDoor(p, t.lastFrom, out byDoor) ? byDoor : p.entry;
			return plan;
		}

		/// <summary>The arrival spot of the door coming from that place, only if you have walked in through it.</summary>
		private static bool UsedDoor(Place p, string from, out string entry)
		{
			entry = null;
			return from != null && p.doorEntries.TryGetValue(from, out entry) && p.used.Contains(entry);
		}

		/// <summary>The FrontDoors setting: arrive at a place through its main door (if you have used it) instead of the nearest one.</summary>
		private static bool FrontDoor(string scene, Place p, out string entry)
		{
			entry = null;
			try
			{
				foreach (string pair in (FastTravelPlugin.FrontDoors.Value ?? "").Split(';'))
				{
					int eq = pair.IndexOf('=');
					if (eq <= 0 || !string.Equals(pair.Substring(0, eq).Trim(), scene, StringComparison.OrdinalIgnoreCase)) continue;
					return p.doorEntries.TryGetValue(pair.Substring(eq + 1).Trim(), out entry) && !string.IsNullOrEmpty(entry);
				}
			}
			catch (Exception) { }
			return false;
		}

		// ---- black screen while arriving at a waypoint ----
		private static float coverUntil = -1f, coverFadeFrom = -1f, coverSince;
		private static Texture2D black;
		private static float fadeToBlackSeconds = 0.6f;
		private static float fadeFromBlackSeconds = 0.8f;

		private static void CoverOn(float seconds, string name) { if (FastTravelPlugin.HideArrival.Value) { coverUntil = Time.unscaledTime + seconds; coverFadeFrom = -1f; coverSince = Time.unscaledTime; } }
		private static void CoverOff() { if (coverUntil > 0f && coverFadeFrom < 0f) coverFadeFrom = Time.unscaledTime; }

		internal static void DrawCover()
		{
			if (coverUntil < 0f) return;
			float a = Mathf.Clamp01((Time.unscaledTime - coverSince) / fadeToBlackSeconds);
			if (coverFadeFrom >= 0f) a = 1 - (Time.unscaledTime - coverFadeFrom) / fadeFromBlackSeconds;
			if (Time.unscaledTime > coverUntil) { a = 0f; }
			if (a <= 0f && coverFadeFrom >= 0f) { coverUntil = -1f; return; }
			if (black == null) { black = new Texture2D(1, 1); black.SetPixel(0, 0, Color.black); black.Apply(); }
			int depth = GUI.depth; Color c = GUI.color;
			GUI.depth = -10000; GUI.color = new Color(1f, 1f, 1f, a);
			GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), black);
			GUI.color = c; GUI.depth = depth;
		}

		/// <summary>A point of interest: the trip to its place, then the walk from the place's door to the spot.</summary>
		internal static Plan PlanPoi(Routes.Poi poi, Vector3 from)
		{
			var plan = new Plan { scene = poi.scene, name = poi.name, point = true, x = poi.x, z = poi.z, ok = true, group = poi.group, key = poi.scene + "|" + poi.name };
			plan.hasLook = poi.hasLook; plan.rotX = poi.rotX; plan.rotY = poi.rotY; plan.y = poi.y; plan.hasY = poi.hasY;
			float perMetre = FastTravelPlugin.MinutesPer100Metres.Value / 100f;
			float perDoor = FastTravelPlugin.MinutesPerDoor.Value;
			float minutes;
			if (poi.scene == FastTravelPlugin.CurrentScene())
			{
				float dx = poi.x - from.x, dz = poi.z - from.z;
				plan.metres = Mathf.Sqrt(dx * dx + dz * dz);
				minutes = plan.metres * perMetre;
				plan.entry = "";
			}
			else
			{
				Routes.Trip t = Routes.Find(FastTravelPlugin.CurrentScene(), from, poi.scene, perMetre, perDoor);
				if (!t.found)
				{
					t.minutes = FastTravelPlugin.MinutesPer100Metres.Value * 2f + perDoor * 3f;
					t.doors = 3;
					t.metres = 0f;
					t.endX = poi.x; t.endZ = poi.z;
				}
				float wx = poi.x - t.endX, wz = poi.z - t.endZ;
				float walk = Mathf.Sqrt(wx * wx + wz * wz);
				minutes = t.minutes + walk * perMetre;
				plan.doors = t.doors;
				plan.metres = t.metres + walk;

				Place p = Visited.Get(poi.scene, false);
				bool known = p != null && !string.IsNullOrEmpty(p.entry);
				string byDoor;
				if (!known) plan.entry = "NONE";
				else plan.entry = UsedDoor(p, t.lastFrom, out byDoor) ? byDoor : p.entry;
			}
			minutes = Mathf.Max(FastTravelPlugin.MinimumMinutes.Value, minutes);
			plan.minutes = Mathf.Max(5, Mathf.RoundToInt(minutes / 5f) * 5);
			return plan;
		}

		internal static string Duration(int minutes)
		{
			int h = minutes / 60, m = minutes % 60;
			if (h == 0) return m + " min";
			return m == 0 ? h + " h" : h + " h " + m + " min";
		}

		/// <summary>Why you can't set off right now, or null if you can.</summary>
		internal static string WhyNot()
		{
			if (travelling) return "You're already on your way.";
			if (!FastTravelPlugin.InGame() || Changelevel.ChangeLevelActive || SaveKeeper.GameIsLoading()) return "Not while the game is loading.";
			if (DialogueController.instance != null && DialogueController.instance.DialogueActive) return "Not in the middle of a conversation.";
			if (WaitingController.instance == null) return "Not right now.";
			if (WaitingController.instance.waitingType != WaitingController.Type.None) return "Not while you're waiting or sleeping.";
			try { if (Crime.instance != null && Crime.instance.ArrestInProgress) return "Not while you're being arrested."; } catch (Exception) { }
			if (FastTravelPlugin.CheckNeeds.Value && PlayerStats.instance != null)
			{
				var r = PlayerStats.instance.tiredness.CanSleep(waiting: true);
				if (r != PlayerStatsTiredness.Reason.None) return Need(r);
			}
			return null;
		}

		private static string Need(PlayerStatsTiredness.Reason r)
		{
			switch (r.ToString())
			{
				case "Hunger": return "You're too hungry to make the trip.";
				case "Thirst": return "You're too thirsty to make the trip.";
				case "Health": return "You're in no shape to make the trip.";
				case "MentalHealth": return "Your head isn't right for a trip now.";
				default: return "You can't make the trip right now (" + r + ").";
			}
		}

		internal static bool Go(Plan plan)
		{
			string why = WhyNot();
			if (why == null && !plan.ok) why = "You don't know the way there yet.";
			if (why == null && !plan.point && plan.scene == FastTravelPlugin.CurrentScene()) why = "You're already here.";
			if (why == null && !SaveController.CheckIfLevelExists(plan.scene)) why = "That place doesn't exist in this version of the game.";
			if (why != null) { FastTravelPlugin.Notify("Travel", why); return false; }

			pending = plan;
			CoverOn(32f, pending.name);
			travelling = true;
			startedAt = Time.unscaledTime;
			FastTravelPlugin.Log.LogInfo("Travelling to " + plan.scene + (plan.point ? " at " + plan.name : "") + " (entry '" + plan.entry + "'): " + plan.minutes + " min, " +
				Mathf.RoundToInt(plan.metres) + " m, " + plan.doors + " doors.");
			WaitingController.instance.SetOnWakeUpCallback(Arrive);
			WaitingController.instance.Wait(plan.minutes * 60, WaitingController.Type.Waiting);
			return true;
		}

		private static void Arrive()
		{
			if (!travelling) return;
			travelling = false;
			FastTravelPlugin.Log.LogInfo("Arriving at " + pending.scene + (pending.point ? " (" + pending.name + ")" : "") + ".");
			if (pending.scene == FastTravelPlugin.CurrentScene())
			{
				if (pending.point && !PlaceAt(pending.x, pending.z, pending.hasY, pending.y)) FastTravelPlugin.Notify("Travel", "No floor under that spot.");
				ApplyLook(pending);
				CoverOff();
				return;
			}
			// Every trip to another scene waits here until the place has settled (a waypoint also gets placed on its spot).
			{
				awaitingPoint = true;
				awaitIsPoint = pending.point;
				awaitScene = pending.scene;
				awaitX = pending.x;
				awaitZ = pending.z;
				awaitY = pending.y;
				awaitHasY = pending.hasY;
				settlePos = Vector3.zero;
				settleSince = Time.unscaledTime;
				verifying = false;
				awaitLook = pending.hasLook;
				awaitRotX = pending.rotX;
				awaitRotY = pending.rotY;
				awaitFrom = Time.unscaledTime;
				awaitUntil = Time.unscaledTime + 30f;
			}
			if (coverUntil > 0f) coverUntil = Time.unscaledTime + 32f;
			travelledTo = pending.scene;
			SaveController.ChangeLevel(pending.scene, string.IsNullOrEmpty(pending.entry) ? "NONE" : pending.entry);
		}

		/// <summary>Turns the camera the way it was when the waypoint was made (the same yaw and pitch the game uses for teleports).</summary>
		private static void ApplyLook(Plan p) { ApplyLook(p.hasLook, p.rotX, p.rotY); }

		private static void ApplyLook(bool has, float rotX, float rotY)
		{
			if (!has) return;
			try
			{
				ThirdPersonCameraController cam = ThirdPersonCameraController.instance;
				if (cam == null) return;
				cam.rotX = rotX;
				cam.rotY = rotY;
				cam.MoveToTarget();
			}
			catch (Exception e) { FastTravelPlugin.Log.LogWarning("Couldn't turn the camera: " + e.Message); }
		}

		/// <summary>Stands the player on the spot, on the floor under it.</summary>
		private static bool PlaceAt(float x, float z, bool hasY, float savedY)
		{
			if (PlayerLocator.instance == null) return false;
			Transform t = PlayerLocator.instance.transform;
			float y = hasY ? savedY + 1.5f : t.position.y;
			RaycastHit hit;
			// No floor under the spot (off the map, or in the air): stay where the door put you.
			bool floor = Physics.Raycast(new Vector3(x, hasY ? y : y + 3f, z), Vector3.down, out hit, hasY ? 6f : 40f, ~0, QueryTriggerInteraction.Ignore);
			if (!floor && !hasY)
			{
				FastTravelPlugin.Log.LogWarning("No floor at " + x + ", " + z + ".");
				return false;
			}
			y = floor ? hit.point.y + 0.1f : savedY;
			CharacterController cc = t.GetComponent<CharacterController>();
			if (cc != null) cc.enabled = false;
			t.position = new Vector3(x, y, z);
			if (cc != null) cc.enabled = true;
			FastTravelPlugin.Log.LogInfo("Placed at " + x + ", " + z + ".");
			return true;
		}

		/// <summary>If the wait ended without calling us back (another mod, an event), don't stay stuck "on the way".</summary>
		internal static void Tick()
		{
			if (awaitingPoint)
			{
				if (Time.unscaledTime > awaitUntil) { awaitingPoint = false; CoverOff(); FastTravelPlugin.Log.LogWarning("Didn't reach the spot in time."); }
				else if (!Changelevel.ChangeLevelActive && FastTravelPlugin.InGame() && !SaveKeeper.GameIsLoading()
					&& FastTravelPlugin.CurrentScene() == awaitScene && Time.unscaledTime - awaitFrom > 1.5f)
				{
					// The place is loaded, but the game may still put you at its entrance. Wait until you've stood still for a second.
					Vector3 now = PlayerPosition();
					if ((now - settlePos).sqrMagnitude > 0.0025f) { settlePos = now; settleSince = Time.unscaledTime; }
					else if (Time.unscaledTime - settleSince >= 1f)
					{
						awaitingPoint = false;
						if (awaitIsPoint)
						{
							if (!PlaceAt(awaitX, awaitZ, awaitHasY, awaitY)) FastTravelPlugin.Notify("Travel", "No floor under that spot; you arrived at the entrance.");
							ApplyLook(awaitLook, awaitRotX, awaitRotY);
							verifying = true;
							verifyUntil = Time.unscaledTime + 6f;
							verifyLast = PlayerPosition();
						}
						CoverOff();
					}
				}
			}
			if (verifying)
			{
				if (Time.unscaledTime > verifyUntil || !FastTravelPlugin.InGame() || FastTravelPlugin.CurrentScene() != awaitScene) verifying = false;
				else
				{
					Vector3 p = PlayerPosition();
					float jump = (p - verifyLast).magnitude;
					float away = Mathf.Sqrt((p.x - awaitX) * (p.x - awaitX) + (p.z - awaitZ) * (p.z - awaitZ));
					verifyLast = p;
					// A jump of more than 2 m in one frame is the game moving you, not you walking.
					if (jump > 2f && away > 2f)
					{
						FastTravelPlugin.Log.LogInfo("The game moved you after arriving; placing you at the spot again.");
						PlaceAt(awaitX, awaitZ, awaitHasY, awaitY);
						ApplyLook(awaitLook, awaitRotX, awaitRotY);
						verifyLast = PlayerPosition();
					}
				}
			}
			if (!travelling) return;
			if (Time.unscaledTime - startedAt < 3f) return;
			if (WaitingController.instance == null || WaitingController.instance.waitingType == WaitingController.Type.None)
			{
				FastTravelPlugin.Log.LogWarning("The wait ended without the trip finishing; arriving now.");
				Arrive();
			}
		}
	}
}
