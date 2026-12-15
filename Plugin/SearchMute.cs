using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace FastTravelMod
{
	/// <summary>
	/// While the search box has focus, the game's key reads report nothing, so typing a letter doesn't trigger a
	/// hotkey. Escape and the pause key are let through: they leave the box (see FastTravelPlugin.PauseKeyGuard).
	/// </summary>
	internal static class SearchMute
	{
		private static readonly string[] ManagerNames = { "IsKeyDown", "IsKeyUp", "IsKey", "GetKeyDown", "GetKeyDownKeyboardOnly", "GetKeyUp", "GetKey", "GetKeyWithHold", "GetAuxiliaryReloadDown" };

		internal static void Patch(Harmony harmony)
		{
			var prefix = new HarmonyMethod(typeof(SearchMute), nameof(Prefix));
			foreach (MethodInfo m in AccessTools.GetDeclaredMethods(typeof(InputManager)).Where(m => ManagerNames.Contains(m.Name) && m.ReturnType == typeof(bool)))
			{
				try { harmony.Patch(m, prefix: prefix); } catch (Exception) { }
			}
			foreach (string n in new[] { "GetKeyDown", "GetKeyUp", "GetKey" })
				foreach (Type arg in new[] { typeof(KeyCode), typeof(string) })
				{
					MethodInfo m = AccessTools.Method(typeof(Input), n, new[] { arg });
					if (m == null) continue;
					try { harmony.Patch(m, prefix: prefix); } catch (Exception) { }
				}
		}

		private static bool Prefix(object[] __args, ref bool __result)
		{
			if (!TravelWindow.Typing || !TravelWindow.IsShowing) return true;
			if (__args != null && __args.Length > 0)
			{
				if (__args[0] is string && (string)__args[0] == "Pause Menu") return true;
				if (__args[0] is KeyCode && (KeyCode)__args[0] == KeyCode.Escape) return true;
			}
			__result = false;
			return false;
		}
	}
}
