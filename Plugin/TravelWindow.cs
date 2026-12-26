using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace FastTravelMod
{
	/// <summary>The list of places, drawn like the game's paper forms: grey paper, ink, ruled lines.</summary>
	internal class TravelWindow : MonoBehaviour
	{
		private static TravelWindow inst;
		/// <summary>True while the search box has focus (the game's keys are muted and Escape leaves the box).</summary>
		internal static bool Typing;
		private static bool pendingUnfocus;
		private bool open;
		private string search = "";
		private Vector2 scroll;
		private string selected;
		private float lastClick;
		private readonly List<Traveller.Plan> rows = new List<Traveller.Plan>();
		private string here, hereName;
		// The "name this spot" dialog for a new waypoint.
		private bool naming, focusNameNext;
		private string newName = "", nameError = "";
		// The "delete this waypoint?" question.
		private bool confirming;
		private Traveller.Plan deleting;

		private static readonly Color Paper = new Color32(187, 185, 176, 255);
		private static readonly Color PaperLight = new Color32(198, 196, 188, 255);
		private static readonly Color Ink = new Color32(52, 52, 49, 255);
		private static readonly Color Rule = new Color32(69, 68, 63, 255);
		private static readonly Color Amber = new Color32(140, 94, 20, 255);
		private static readonly Color Faded = new Color32(110, 108, 100, 255);
		private Texture2D texPaper, texLight, texRule, texAmber, texDark;
		private GUIStyle title, label, small, rowStyle, rowSel, header, button, field;
		private Font font;

		private void Awake() { inst = this; }

		internal static bool IsShowing { get { return inst != null && inst.open; } }

		internal static void CloseFromKey() { if (inst != null) inst.Close(); }

		/// <summary>Escape while typing: take the focus out of the search box, keep the window open.</summary>
		internal static void UnfocusFromKey() { Typing = false; pendingUnfocus = true; }

		internal static void Toggle()
		{
			if (inst == null) return;
			if (inst.open) inst.Close();
			else inst.Open();
		}

		private void Open()
		{
			if (!FastTravelPlugin.InGame()) { FastTravelPlugin.Log.LogInfo("F5: not in a game scene yet."); return; }
			string why = Traveller.WhyNot();
			if (why != null) { FastTravelPlugin.Notify("Travel", why); return; }
			here = FastTravelPlugin.CurrentScene();
			hereName = Routes.InfoFor(here).name;
			Refresh();
			FastTravelPlugin.Log.LogInfo("F5: opening with " + rows.Count + " places (" + Visited.Places.Count + " visited).");
			if (rows.Count == 0) { FastTravelPlugin.Notify("Travel", "You haven't been anywhere else yet. Places are added as you enter them."); return; }
			open = true;
			naming = false; newName = ""; nameError = ""; confirming = false;
			search = "";
			scroll = Vector2.zero;
			selected = null;
			try { GameController.instance.ControlsDisabled(gameObject, ShowCursor: true); } catch (Exception) { }
		}

		private void Close()
		{
			if (!open) return;
			open = false; confirming = false;
			naming = false;
			Typing = false;
			pendingUnfocus = true;
			try { GameController.instance.ControlsEnabled(gameObject); } catch (Exception) { }
		}

		private void Refresh()
		{
			rows.Clear();
			Vector3 pos = Traveller.PlayerPosition();
			// Only places you have entered: the story decides what is unlocked, and the mod follows what you have been to.
			IEnumerable<string> candidates = Visited.Places.Keys.ToList();
			var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			foreach (string scene in candidates)
			{
				if (string.Equals(scene, here, StringComparison.OrdinalIgnoreCase)) continue;
				Traveller.Plan plan = Traveller.PlanTo(scene, pos);
				if (plan.ok) { rows.Add(plan); names.Add(plan.group + "|" + plan.name); }
			}
			// Points of interest: always listed. One that shares its name with a place above is that place's door, so it's left out.
			foreach (Routes.Poi poi in Routes.AllPois())
			{
				if (names.Contains(poi.group + "|" + poi.name)) continue;
				if (!poi.hasPoint)
				{
					// A building: travel to the place behind its door, like a place you've entered.
					Traveller.Plan door = Traveller.PlanTo(poi.scene, pos);
					if (!door.ok) continue;
					if (poi.via != null)
					{
						// A spot out in a street: only once you've found it on your map, and you arrive beside its door.
						Place street = Visited.Get(poi.scene, false);
						string byDoor;
						if (!OnMap(poi) || street == null || !street.doorEntries.TryGetValue(poi.via, out byDoor)) continue;
						door.entry = byDoor;
					}
					door.name = poi.name;
					door.group = poi.group;
					door.key = poi.scene + "|" + poi.name;
					rows.Add(door);
					continue;
				}
				Place visitedPlace = Visited.Get(poi.scene, false);
				if (visitedPlace == null || string.IsNullOrEmpty(visitedPlace.entry)) continue;
				// Spots out in a street also need their marker on your map.
				if (poi.scene.StartsWith("Open Sewer", StringComparison.OrdinalIgnoreCase) && !OnMap(poi)) continue;
				rows.Add(Traveller.PlanPoi(poi, pos));
			}
			// Your own waypoints: the same trip as a point of interest, listed under their own group.
			try
			{
				foreach (Routes.Poi wp in Waypoints.AsPois())
				{
					Traveller.Plan wpPlan = Traveller.PlanPoi(wp, pos);
					wpPlan.key = "wp|" + wpPlan.key;
					rows.Add(wpPlan);
				}
			}
			catch (Exception e) { FastTravelPlugin.Log.LogWarning("Couldn't list the waypoints: " + e.Message); }
			rows.Sort((a, b) =>
			{
				int g = string.Compare(a.group, b.group, StringComparison.OrdinalIgnoreCase);
				return g != 0 ? g : string.Compare(a.name, b.name, StringComparison.OrdinalIgnoreCase);
			});
		}

		/// <summary>True when the game has put a marker with this name on your map ("Discovered: ...").</summary>
		private static bool OnMap(Routes.Poi poi)
		{
			if (MapController.instance == null) return false;
			foreach (MapController.MapInfo map in MapController.instance.mapInfos)
				foreach (MapController.LandmarkInfo mark in map.landmarkInfos)
				{
					if (mark.landmark == null || !string.Equals(mark.landmark.title, poi.name, StringComparison.OrdinalIgnoreCase)) continue;
					// Two streets both have a "Portapotty", so a spot with coordinates must be near its marker.
					Vector3 at = mark.GetPosition();
					if (!poi.hasPoint || new Vector2(at.x - poi.x, at.z - poi.z).magnitude < 10f) return true;
				}
			return false;
		}

		private void Update()
		{
			if (!open) return;
			if (!FastTravelPlugin.InGame() || Changelevel.ChangeLevelActive) { Close(); return; }
			// Esc (the game's pause key) is taken by FastTravelPlugin.PauseKeyGuard, so it closes this window instead of pausing
			// While naming a waypoint, Escape cancels the name and Enter saves it (the window stays open).
			if (naming)
			{
				if (Input.GetKeyDown(KeyCode.Escape)) CancelNaming();
				else if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) TrySaveWaypoint();
			}
			if (confirming)
			{
				if (Input.GetKeyDown(KeyCode.Escape)) CancelDelete();
				else if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) ConfirmDelete();
			}
			if (Input.GetKeyDown(KeyCode.Tab)) Close();
		}

		private void OnDestroy() { Close(); }

		private static Texture2D Tex(Color c)
		{
			var t = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
			t.SetPixel(0, 0, c);
			t.Apply();
			return t;
		}

		// The typewriter fonts only exist on some systems (not under Wine/Proton, or on a bare Windows). Unity then hands
		// back a font that draws nothing, which showed as an empty window. Use one only if it is installed and draws.
		private static bool Draws(Font f)
		{
			try
			{
				if (f == null) return false;
				f.RequestCharactersInTexture("Travel 0123", 18, FontStyle.Normal);
				CharacterInfo ci;
				return f.GetCharacterInfo('T', out ci, 18, FontStyle.Normal) && ci.advance > 0;
			}
			catch (Exception) { return false; }
		}

		private static Font PickFont()
		{
			try
			{
				string[] installed = Font.GetOSInstalledFontNames();
				// The typewriter look first, then plain fonts that nearly every system has (Windows, Wine/Proton, Linux).
				foreach (string want in new[] { "Lucida Sans Typewriter", "Courier New", "Consolas", "Arial", "Segoe UI", "Tahoma", "Verdana", "DejaVu Sans", "Liberation Sans", "Noto Sans" })
				{
					string found = null;
					foreach (string have in installed) if (string.Equals(have, want, StringComparison.OrdinalIgnoreCase)) { found = have; break; }
					if (found == null) continue;
					Font f = Font.CreateDynamicFontFromOSFont(found, 18);
					if (Draws(f)) return f;
				}
				// Unity's own built-in font (the name differs between Unity versions).
				foreach (string n in new[] { "LegacyRuntime.ttf", "Arial.ttf" })
				{
					try { Font f = Resources.GetBuiltinResource<Font>(n); if (Draws(f)) return f; } catch (Exception) { }
				}
				// Last resort: any installed font that draws.
				int tried = 0;
				foreach (string have in installed)
				{
					if (tried++ > 40) break;
					Font f = Font.CreateDynamicFontFromOSFont(have, 18);
					if (Draws(f)) return f;
				}
			}
			catch (Exception) { }
			return null;   // the game's own GUI font
		}

		private void Styles()
		{
			if (title != null && texPaper != null) return;
			texPaper = Tex(Paper); texLight = Tex(PaperLight); texRule = Tex(Rule); texAmber = Tex(Amber); texDark = Tex(Ink);
			font = PickFont();
			Func<int, FontStyle, Color, GUIStyle> mk = (size, st, c) =>
			{
				var s = new GUIStyle(GUI.skin.label) { fontSize = size, fontStyle = st, wordWrap = false, clipping = TextClipping.Clip };
				if (font != null) s.font = font;
				s.normal.textColor = c;
				return s;
			};
			title = mk(26, FontStyle.Bold, Ink);
			label = mk(17, FontStyle.Normal, Ink);
			small = mk(14, FontStyle.Normal, Faded);
			header = mk(14, FontStyle.Bold, Amber);
			rowStyle = mk(17, FontStyle.Normal, Ink);
			rowStyle.padding = new RectOffset(10, 10, 4, 4);
			rowStyle.hover.background = texLight; rowStyle.hover.textColor = Ink;
			rowSel = new GUIStyle(rowStyle);
			rowSel.normal.background = texAmber; rowSel.normal.textColor = new Color32(236, 235, 230, 255);
			rowSel.hover.background = texAmber; rowSel.hover.textColor = rowSel.normal.textColor;
			button = mk(16, FontStyle.Bold, new Color32(236, 235, 230, 255));
			button.alignment = TextAnchor.MiddleCenter;
			button.normal.background = texDark;
			button.hover.background = texAmber; button.hover.textColor = button.normal.textColor;
			button.active.background = texAmber; button.active.textColor = button.normal.textColor;
			field = new GUIStyle(GUI.skin.textField) { fontSize = 17, padding = new RectOffset(8, 8, 5, 5) };
			if (font != null) field.font = font;
			field.normal.background = texLight; field.normal.textColor = Ink;
			field.focused.background = texLight; field.focused.textColor = Ink;
			field.hover.background = texLight; field.hover.textColor = Ink;
		}

		private void Box(Rect r, Texture2D t) { GUI.DrawTexture(r, t); }

		private void Frame(Rect r)
		{
			Box(r, texPaper);
			Box(new Rect(r.x, r.y, r.width, 2), texRule);
			Box(new Rect(r.x, r.yMax - 2, r.width, 2), texRule);
			Box(new Rect(r.x, r.y, 2, r.height), texRule);
			Box(new Rect(r.xMax - 2, r.y, 2, r.height), texRule);
			var inner = new Rect(r.x + 6, r.y + 6, r.width - 12, r.height - 12);
			Box(new Rect(inner.x, inner.y, inner.width, 1), texRule);
			Box(new Rect(inner.x, inner.yMax - 1, inner.width, 1), texRule);
			Box(new Rect(inner.x, inner.y, 1, inner.height), texRule);
			Box(new Rect(inner.xMax - 1, inner.y, 1, inner.height), texRule);
		}

		private void OnGUI()
		{
			if (!open) return;
			Styles();
			if (pendingUnfocus) { GUI.FocusControl(null); pendingUnfocus = false; }
			Event esc = Event.current;
			if (esc.type == EventType.KeyDown && esc.keyCode == KeyCode.Escape && GUI.GetNameOfFocusedControl() == "ft_search") { GUI.FocusControl(null); esc.Use(); }
			float scale = Mathf.Max(0.6f, Screen.height / 1080f);
			Matrix4x4 old = GUI.matrix;
			GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
			float w = 680f, h = 760f;
			float sw = Screen.width / scale, sh = Screen.height / scale;
			var r = new Rect((sw - w) / 2f, (sh - h) / 2f, w, h);
			GUI.depth = -1000;
			Box(new Rect(0, 0, sw, sh), Tex2(new Color(0, 0, 0, 0.45f)));
			Frame(r);

			float x = r.x + 26, y = r.y + 22, cw = w - 52;
			GUI.Label(new Rect(x, y, cw, 34), "WHERE TO?", title);
			GUI.Label(new Rect(x, y + 4, cw, 30), "Travel by foot", new GUIStyle(small) { alignment = TextAnchor.UpperRight });
			y += 38;
			GUI.Label(new Rect(x, y, cw, 24), "You are at: " + hereName, small);
			y += 28;
			Box(new Rect(x, y, cw, 1), texRule);
			y += 10;
			GUI.Label(new Rect(x, y + 4, 80, 26), "Search", label);
			GUI.SetNextControlName("ft_search");
			search = GUI.TextField(new Rect(x + 86, y, cw - 86, 32), search ?? "", 40, field);
			y += 44;

			var list = Filtered();
			float listH = h - (y - r.y) - 120;
			var view = new Rect(x, y, cw, listH);
			Box(new Rect(view.x - 1, view.y - 1, view.width + 2, view.height + 2), texRule);
			Box(view, texPaper);
			float contentH = 0f;
			string lastGroup = null;
			foreach (var p in list)
			{
				string g = p.group;
				if (g != lastGroup) { contentH += 30; lastGroup = g; }
				contentH += 32;
			}
			GUI.enabled = !naming && !confirming;
			scroll = GUI.BeginScrollView(view, scroll, new Rect(0, 0, cw - 20, Mathf.Max(contentH, listH - 2)));
			float ly = 0f;
			lastGroup = null;
			foreach (var p in list)
			{
				string g = p.group;
				if (g != lastGroup)
				{
					lastGroup = g;
					GUI.Label(new Rect(10, ly + 8, cw - 40, 20), g.ToUpperInvariant(), header);
					Box(new Rect(10, ly + 27, cw - 40, 1), texRule);
					ly += 30;
				}
				bool sel = p.key == selected;
				var row = new Rect(0, ly, cw - 20, 32);
				if (GUI.Button(row, p.name, sel ? rowSel : rowStyle))
				{
					if (sel && Time.unscaledTime - lastClick < 0.4f) { Travel(p); break; }
					selected = p.key;
					lastClick = Time.unscaledTime;
				}
				var t = new GUIStyle(sel ? rowSel : rowStyle) { alignment = TextAnchor.MiddleRight };
				t.normal.background = null; t.hover.background = null;
				GUI.Label(row, Traveller.Duration(p.minutes), t);
				ly += 32;
			}
			if (list.Count == 0) GUI.Label(new Rect(10, 10, cw - 40, 24), "No place you've been matches that.", small);
			GUI.EndScrollView();
			GUI.enabled = true;

			y += listH + 14;
			Box(new Rect(x, y, cw, 1), texRule);
			y += 12;
			Traveller.Plan? chosen = null;
			foreach (var p in rows) if (p.key == selected) { chosen = p; break; }
			if (chosen.HasValue)
			{
				var c = chosen.Value;
				GUI.Label(new Rect(x, y, cw, 24), c.name + "  -  about " + Traveller.Duration(c.minutes), label);
				GUI.Label(new Rect(x, y + 24, cw, 22), Mathf.RoundToInt(c.metres) + " m on foot, " + c.doors + (c.doors == 1 ? " door" : " doors") + " on the way.", small);
			}
			else GUI.Label(new Rect(x, y, cw, 24), "Pick a place you've been. The hours pass as you walk.", small);
			y += 54;
			GUI.enabled = !naming;
			GUI.enabled = !naming && !confirming;
			if (GUI.Button(new Rect(r.xMax - 26 - 120, y, 120, 36), "CLOSE", button)) Close();
			if (GUI.Button(new Rect(x, y, 170, 36), "NEW WAYPOINT", button) && !naming && !confirming) StartNaming();
			// Your own waypoints can be deleted, after a yes/no question.
			bool mine = chosen.HasValue && chosen.Value.key != null && chosen.Value.key.StartsWith("wp|", StringComparison.Ordinal);
			GUI.enabled = !naming && !confirming && mine;
			if (GUI.Button(new Rect(x + 180, y, 180, 36), "DELETE WAYPOINT", button) && mine) { deleting = chosen.Value; confirming = true; }
			GUI.enabled = !naming && !confirming && chosen.HasValue;
			if (GUI.Button(new Rect(r.xMax - 26 - 120 - 10 - 130, y, 130, 36), "SET OFF", button) && chosen.HasValue) Travel(chosen.Value);
			GUI.enabled = true;

			if (!naming && !confirming && Event.current.type == EventType.KeyDown && (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter))
			{
				if (chosen.HasValue) Travel(chosen.Value);
				else if (list.Count == 1) Travel(list[0]);
				Event.current.Use();
			}
			// Only while the window is still open: Travel() closes it, and the focus can still read as ft_search here.
			if (naming) DrawNaming(r);
			if (confirming) DrawConfirm(r);
			string focusedNow = GUI.GetNameOfFocusedControl();
			Typing = open && (focusedNow == "ft_search" || focusedNow == "ft_wpname");
			GUI.matrix = old;
		}

		/// <summary>Escape from the game's pause key: cancels the naming dialog if it is open. Returns true if it did.</summary>
		internal static bool CancelNamingFromKey()
		{
			if (inst != null && inst.confirming) { inst.CancelDelete(); return true; }
			if (inst == null || !inst.naming) return false;
			inst.CancelNaming();
			return true;
		}

		/// <summary>Starts naming a waypoint at your current spot.</summary>
		private void StartNaming()
		{
			try
			{
				if (!FastTravelPlugin.InGame() || PlayerLocator.instance == null)
				{
					FastTravelPlugin.Notify("Waypoint", "You can only name a spot while you're in the game.");
					return;
				}
				naming = true;
				newName = "";
				nameError = "";
				focusNameNext = true;
			}
			catch (Exception e)
			{
				FastTravelPlugin.Log.LogWarning("Couldn't start a waypoint: " + e);
				FastTravelPlugin.Notify("Waypoint", "Couldn't start a waypoint. See the log.");
			}
		}

		private void CancelNaming()
		{
			naming = false;
			newName = "";
			nameError = "";
			pendingUnfocus = true;
		}

		/// <summary>Saves the waypoint at your spot. Problems are shown in the dialog, never thrown to the game.</summary>
		private void TrySaveWaypoint()
		{
			try
			{
				if (!FastTravelPlugin.InGame() || PlayerLocator.instance == null)
				{
					nameError = "You can only name a spot while you're in the game.";
					return;
				}
				Vector3 pos = PlayerLocator.instance.transform.position;
				string scene = FastTravelPlugin.CurrentScene();
				// The way you are looking: the camera's yaw and pitch, so travelling there turns you the same way.
				ThirdPersonCameraController cam = ThirdPersonCameraController.instance;
				bool hasLook = cam != null;
				Waypoints.Add(scene, newName, pos.x, pos.z, pos.y, hasLook, hasLook ? cam.rotX : 0f, hasLook ? cam.rotY : 0f);
				string saved = newName.Trim();
				CancelNaming();
				Refresh();
				selected = "wp|" + scene + "|" + saved;
				FastTravelPlugin.Notify("Waypoint", "Saved '" + saved + "' here.");
			}
			catch (WaypointException e)
			{
				nameError = e.Message;
			}
			catch (Exception e)
			{
				FastTravelPlugin.Log.LogWarning("Couldn't save the waypoint: " + e);
				nameError = "Couldn't save the waypoint. See the log.";
			}
		}

		/// <summary>The small dialog that asks for the name, drawn on top of the list.</summary>
		private void DrawNaming(Rect r)
		{
			float mw = 460f, mh = 196f;
			var m = new Rect(r.x + (r.width - mw) / 2f, r.y + (r.height - mh) / 2f, mw, mh);
			Frame(m);
			float mx = m.x + 22, my = m.y + 18, mcw = mw - 44;
			GUI.Label(new Rect(mx, my, mcw, 26), "NAME THIS SPOT", label);
			GUI.Label(new Rect(mx, my + 28, mcw, 22), "Waypoint at: " + hereName, small);
			GUI.SetNextControlName("ft_wpname");
			if (focusNameNext) { GUI.FocusControl("ft_wpname"); focusNameNext = false; }
			// Escape and Enter are read here, before the text field gets them: Escape cancels, Enter saves.
			Event key = Event.current;
			if (key.type == EventType.KeyDown && key.keyCode == KeyCode.Escape)
			{
				key.Use();
				FastTravelPlugin.Log.LogInfo("Waypoint name: Escape cancelled it.");
				CancelNaming();
				return;
			}
			if (key.type == EventType.KeyDown && (key.keyCode == KeyCode.Return || key.keyCode == KeyCode.KeypadEnter || key.character == '\n' || key.character == '\r'))
			{
				key.Use();
				FastTravelPlugin.Log.LogInfo("Waypoint name: Enter saves it.");
				TrySaveWaypoint();
				return;
			}
			newName = GUI.TextField(new Rect(mx, my + 56, mcw, 32), newName ?? "", Waypoints.MaxNameLength, field);
			if (!string.IsNullOrEmpty(nameError)) GUI.Label(new Rect(mx, my + 92, mcw, 22), nameError, small);

			Event e = Event.current;
			bool enter = e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
				&& GUI.GetNameOfFocusedControl() == "ft_wpname";
			if (enter) e.Use();
			bool save = GUI.Button(new Rect(m.xMax - 22 - 150 - 12 - 150, m.yMax - 18 - 36, 150, 36), "SAVE", button);
			if (GUI.Button(new Rect(m.xMax - 22 - 150, m.yMax - 18 - 36, 150, 36), "CANCEL", button)) CancelNaming();
			else if (save) TrySaveWaypoint();
		}

		/// <summary>Deletes one of your waypoints and refreshes the list.</summary>
		private void DeleteWaypoint(Traveller.Plan p)
		{
			try
			{
				Waypoints.Remove(p.scene, p.name);
				confirming = false;
				selected = null;
				Refresh();
				FastTravelPlugin.Notify("Waypoint", "Deleted '" + p.name + "'.");
			}
			catch (WaypointException e)
			{
				FastTravelPlugin.Notify("Waypoint", e.Message);
			}
			catch (Exception e)
			{
				FastTravelPlugin.Log.LogWarning("Couldn't delete the waypoint: " + e);
				FastTravelPlugin.Notify("Waypoint", "Couldn't delete the waypoint. See the log.");
			}
		}

		private void CancelDelete() { confirming = false; }

		private void ConfirmDelete()
		{
			confirming = false;
			DeleteWaypoint(deleting);
		}

		/// <summary>The yes/no question before a waypoint is deleted. Enter = yes, Esc = no.</summary>
		private void DrawConfirm(Rect r)
		{
			float mw = 460f, mh = 176f;
			var m = new Rect(r.x + (r.width - mw) / 2f, r.y + (r.height - mh) / 2f, mw, mh);
			Frame(m);
			float mx = m.x + 22, my = m.y + 18, mcw = mw - 44;
			GUI.Label(new Rect(mx, my, mcw, 26), "DELETE THIS WAYPOINT?", label);
			GUI.Label(new Rect(mx, my + 34, mcw, 26), deleting.name, label);
			GUI.Label(new Rect(mx, my + 64, mcw, 22), "Enter = yes, Esc = no.", small);
			Event key = Event.current;
			if (key.type == EventType.KeyDown)
			{
				if (key.keyCode == KeyCode.Escape) { key.Use(); CancelDelete(); return; }
				if (key.keyCode == KeyCode.Return || key.keyCode == KeyCode.KeypadEnter || key.character == '\n' || key.character == '\r') { key.Use(); ConfirmDelete(); return; }
			}
			bool yes = GUI.Button(new Rect(m.xMax - 22 - 150 - 12 - 150, m.yMax - 18 - 36, 150, 36), "YES", button);
			if (GUI.Button(new Rect(m.xMax - 22 - 150, m.yMax - 18 - 36, 150, 36), "NO", button)) CancelDelete();
			else if (yes) ConfirmDelete();
		}

		private Texture2D shade;
		private Texture2D Tex2(Color c) { if (shade == null) shade = Tex(c); return shade; }

		private List<Traveller.Plan> Filtered()
		{
			string q = (search ?? "").Trim();
			if (q.Length == 0) return rows;
			// "quoted" searches match the place name only (skips group and scene).
			if (q.Length >= 2 && q[0] == '"' && q[q.Length - 1] == '"')
			{
				string nameOnly = q.Substring(1, q.Length - 2).Trim();
				if (nameOnly.Length == 0) return rows;
				return rows.Where(p => p.name.IndexOf(nameOnly, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
			}
			return rows.Where(p => p.name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0
				|| p.group.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0
				|| p.scene.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
		}

		private void Travel(Traveller.Plan p)
		{
			Close();
			Traveller.Go(p);
		}
	}
}
