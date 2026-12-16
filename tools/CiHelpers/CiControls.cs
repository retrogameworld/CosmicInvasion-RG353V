// CI-RG353V: default fight buttons for the RG353V : Y light attack, B jump, X heavy attack, A special.
// The game's defaults (Content/InputActions/Player.zpbn): jump A, attack X, power attack Y, special RB, dodge/block/parry B.
// After InputActionManager.Load the "Player" set's DEFAULT pad button of these actions is replaced (CI_FIGHTKEYS,
// action=button pairs; default jump B, attack Y, power attack X, special A, dodge/block/parry RB).
// The "Menu" set is untouched (A confirm, B back). A player's own remapping (custom inputs in the save) still wins.
// CI_FIGHTKEYS=0 off.
// CI_INPUTLOG=1 prints every action's default inputs at load.
using System;
using System.Collections.Generic;
using Paris.Engine.Input;

namespace CiHelpers
{
    public static class CiControls
    {
        const string DefaultMap = "PlayerJump=B,PlayerAttack=Y,PlayerPowerAttack=X,PlayerSpecialAttack=A,PlayerDodgeBlockParry=RightShoulder";

        public static void OnLoaded(InputActionManager mgr)
        {
            try
            {
                bool log = Environment.GetEnvironmentVariable("CI_INPUTLOG") == "1";
                string spec = Environment.GetEnvironmentVariable("CI_FIGHTKEYS");
                if (string.IsNullOrEmpty(spec)) spec = DefaultMap;
                var map = new Dictionary<string, int>();
                if (spec != "0")
                    foreach (var pair in spec.Split(','))
                    {
                        var kv = pair.Split('=');
                        if (kv.Length == 2 && Enum.TryParse(kv[1].Trim(), out ParisButton to))
                            map[kv[0].Trim()] = (int)to;
                    }
                int changed = 0;
                foreach (var set in mgr.ActionSets)
                {
                    bool player = set.Name == "Player";
                    foreach (var a in set.Actions)
                    {
                        if (log) Console.WriteLine("CI_INPUT " + set.Name + "." + a.Name + ": " + Describe(a.DefaultInputs.List));
                        if (!player || map.Count == 0) continue;
                        if (!map.TryGetValue(a.Name, out int nb)) continue;
                        foreach (var d in a.DefaultInputs.List)
                            if (d.Source == InputSource.GamepadButton && d.ComboGroupIndex == InputData.ComboGroup.None) { d.InputID = nb; changed++; break; }
                    }
                }
                if (map.Count > 0) Console.WriteLine("CI-RG353V: fight buttons " + spec + " (" + changed + " default inputs)");
                if (log)
                    foreach (var set in mgr.ActionSets)
                        if (set.Name == "Player")
                            foreach (var a in set.Actions) Console.WriteLine("CI_INPUT now " + a.Name + ": " + Describe(a.DefaultInputs.List));
            }
            catch (Exception e) { Console.WriteLine("CI-RG353V: CiControls " + e.Message); }
        }

        static string Describe(List<InputData> l)
        {
            var parts = new List<string>();
            foreach (var d in l)
                parts.Add(d.Source + ":" + (d.Source == InputSource.GamepadButton ? ((ParisButton)d.InputID).ToString() : d.InputID.ToString())
                          + (d.ComboGroupIndex != InputData.ComboGroup.None ? "+" + d.ComboGroupIndex : "") + (d.SwapAandB ? "(swapAB)" : ""));
            return string.Join(" ", parts);
        }
    }
}
