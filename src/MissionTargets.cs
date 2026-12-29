using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using NuclearOption.SavedMission;
using NuclearOption.SavedMission.Objectives;

namespace Flightview
{
    internal sealed class MissionTargets
    {
        private static readonly FieldInfo Pending = AccessTools.Field(typeof(CompleteOrderObjective<SavedUnit>), "completeList");
        private static readonly FieldInfo PendingSites = AccessTools.Field(typeof(CompleteOrderObjective<SavedAirbase>), "completeList");
        internal readonly HashSet<Unit> DestroyMarkers = new HashSet<Unit>();
        // Capture sites are presentation-only. A base never becomes a unit contact.
        internal readonly List<SavedAirbase> CaptureSites = new List<SavedAirbase>();
        // Other visible mission positions (for example a search waypoint)
        // are map annotations only. They cannot create combat contacts.
        internal readonly List<GlobalPosition> Locations = new List<GlobalPosition>();
        private readonly HashSet<Airbase> seen = new HashSet<Airbase>();
        private readonly Action<SavedUnit> addPending;
        private readonly Action<SavedAirbase> addSite;
        private FactionHQ viewing;
        internal MissionTargets() { addPending = AddPending; addSite = AddSite; }

        private void AddSite(SavedAirbase site)
        {
            Airbase live;
            if (site == null || !site.TryGetAirbase(out live) || !live || live.CurrentHQ == viewing || !seen.Add(live)) return;
            CaptureSites.Add(site);
        }

        private void AddPending(SavedUnit item)
        {
            if (item == null) return;
            Unit unit;
            if (!UnitRegistry.TryGetUnit(item.UniqueName, out unit, false)) unit = item.Unit;
            if (!unit || unit.disabled) return;
            DestroyMarkers.Add(unit);
        }

        internal void Refresh(FactionHQ faction)
        {
            DestroyMarkers.Clear();
            CaptureSites.Clear();
            Locations.Clear();
            seen.Clear();
            viewing = faction;
            List<Objective> active;
            if (!faction || MissionManager.Runner == null || !MissionPosition.TryGetActiveObjectives(faction, out active)) return;
            foreach (var objective in active)
            {
                if (objective == null || objective.SavedObjective == null || objective.SavedObjective.Hidden) continue;
                if (objective is DestroyUnitObjective && Pending != null)
                {
                    var pending = Pending.GetValue(objective) as IObjectiveList<SavedUnit>;
                    if (pending != null) pending.ForeachNotComplete(addPending);
                }
                else if (objective is CaptureAirbaseObjective && PendingSites != null)
                {
                    var sites = PendingSites.GetValue(objective) as IObjectiveList<SavedAirbase>;
                    if (sites != null) sites.ForeachNotComplete(addSite);
                }
                else if (objective is IObjectiveWithPosition)
                {
                    // Follow the game's objective marker manager. Read the
                    // published positions only after the Hidden check above.
                    var points=((IObjectiveWithPosition)objective).Positions;
                    if(points!=null)for(int i=0;i<points.Count;i++)Locations.Add(points[i].Position);
                }
            }
        }
    }
}
