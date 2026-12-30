using System;
using System.Collections.Generic;
using UnityEngine;

namespace Flightview
{
    internal sealed partial class FlightHudOverlay
    {
        private readonly MissionTargets missionTargets = new MissionTargets();

        private sealed class ObservedBearing
        {
            internal Unit Owner;
            internal float? Degrees;
            internal float East, North, Time;
            internal bool HasFix;
        }
        // Enemies have a sensor track. Friendly map symbols may only have a unit.
        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<object,ObservedBearing> bearings =
            new System.Runtime.CompilerServices.ConditionalWeakTable<object,ObservedBearing>();

        private struct Contact
        {
            public Unit Unit;
            public Vector3 LocalPosition;
            public UnitMapIcon MapIcon;
            public TrackingInfo Track;
            public bool Friendly, Selected, Designated, ShowTargetLabel, MissionMarkerOnly, MissileSymbol, AirToAir;
            public bool Hostile, Immediate;
            public float? MapBearing;
        }
        private readonly List<Contact> contacts = new List<Contact>();

        private void RefreshContacts(Aircraft plane)
        {
            var hq = plane.NetworkHQ;
            contacts.Clear();
            missionTargets.Refresh(hq);
            var map = DynamicMap.i;
            if (hq && map && map.mapIcons != null)
                foreach (var icon in map.mapIcons)
                {
                    var marker = icon as UnitMapIcon;
                    if (!MapContacts.Visible(marker) || marker.unit == plane) continue;
                    var faction = MapContacts.Faction(marker.unit);
                    if (faction || missionTargets.DestroyMarkers.Contains(marker.unit)) AddContact(plane, marker.unit, marker, faction == hq);
                }
            foreach (var unit in missionTargets.DestroyMarkers)
            {
                UnitMapIcon icon;
                if (unit != plane && MapContacts.Faction(unit) != hq && !MapContacts.TryGet(unit, out icon))
                    AddContact(plane, unit, null, false);
            }
            foreach (var building in FlightviewPlugin.Instance.Targeting.SelectedBuildings)
            {
                UnitMapIcon icon;
                if (building && !building.disabled && !missionTargets.DestroyMarkers.Contains(building) && !MapContacts.TryGet(building, out icon))
                    AddContact(plane, building, null, false);
            }
        }

        private void AddContact(Aircraft plane, Unit unit, UnitMapIcon icon, bool friendly)
        {
            var round = unit as Missile;
            if (round && (round.owner == plane || (plane.persistentID != PersistentID.None && round.ownerID == plane.persistentID))) return;
            var weapon = TargetingProvider.RoundWeapon(round);
            var faction = MapContacts.Faction(unit);
            bool missile = round && TargetingProvider.IsMissileWeapon(weapon);
            bool hostile = faction && faction != plane.NetworkHQ;
            var track = icon ? MapContacts.Track(icon) : null;
            contacts.Add(new Contact { Unit = unit, MapIcon = icon, Track = track,
                LocalPosition = icon ? MapContacts.Position(icon, track) : unit.transform.position,
                MapBearing = icon ? ContactBearing(unit, track, missile) : null, MissionMarkerOnly = !icon, Friendly = friendly,
                Immediate = hostile && icon && IsImmediate(plane,unit,track),
                MissileSymbol = missile,
                AirToAir = missile && TargetingProvider.IsAircraftAirToAir(round, weapon), Hostile = hostile, ShowTargetLabel = !friendly && missionTargets.DestroyMarkers.Contains(unit) });
        }

        private float? ContactBearing(Unit unit, TrackingInfo track, bool missile)
        {
            if (!missile && !(unit is Aircraft) && !(unit is Ship) &&
                !(unit.definition && unit.definition.mapOrient && DisplayPlan.NativeIcons)) return null;
            object key=(object)track ?? unit;
            ObservedBearing sample;
            bool known=bearings.TryGetValue(key,out sample) && sample.Owner==unit;
            if(track!=null && !track.Observed())
            {
                if(!known)return null;
                sample.HasFix=false; // Never infer a course through a sensor gap.
                return sample.Degrees;
            }
            if(!known)
            {
                if(sample!=null)bearings.Remove(key);
                sample=new ObservedBearing { Owner=unit };
                bearings.Add(key,sample);
            }
            if(!missile)
            {
                sample.Degrees=RadarProjection.From(unit.transform).Heading;
                return sample.Degrees;
            }

            // Travel in the horizontal world plane determines the tip. A pitch
            // or roll through vertical can flip Euler yaw by half a turn.
            var at=unit.transform.position.ToGlobalPosition();
            var body=unit.rb;
            float now=Time.time;
            var v=body && !body.isKinematic ? body.linearVelocity : default(Vector3);
            float? course=RadarProjection.Course(v.x,v.z,1f);
            if(!course.HasValue && sample.HasFix && now>=sample.Time && now-sample.Time<.5f)
                course=RadarProjection.Course(at.x-sample.East,at.z-sample.North,.0625f);
            if(course.HasValue || !sample.HasFix || now<sample.Time || now-sample.Time>=.5f)
            {
                sample.East=at.x; sample.North=at.z; sample.Time=now;
                sample.HasFix=true;
            }
            // Network bodies can pause between observed position samples. Hold
            // the last valid course, or the projected nose until motion is seen.
            if(course.HasValue)sample.Degrees=course;
            else if(!sample.Degrees.HasValue)
            {
                var nose=unit.transform.forward;
                sample.Degrees=RadarProjection.Course(nose.x,nose.z,.000001f);
            }
            return sample.Degrees;
        }

        private void UpdateContactPositions(Aircraft plane)
        {
            // Use the render pose for the scope. A stale map UI selection is not a lock.
            var mode = FlightviewPlugin.Instance.Targeting;
            var manager = plane.weaponManager;
            for (int i = contacts.Count - 1; i >= 0; i--)
            {
                var c = contacts[i];
                if (!c.Unit || c.Unit.disabled || (!c.MissionMarkerOnly &&
                    (!MapContacts.Visible(c.MapIcon) || c.MapIcon.unit != c.Unit)))
                {
                    contacts.RemoveAt(i);
                    continue;
                }
                c.LocalPosition = c.MissionMarkerOnly ? (c.Unit is Building ? TargetingProvider.BuildingPoint((Building)c.Unit) : c.Unit.transform.position) : MapContacts.Position(c.MapIcon, c.Track);
                if (c.MapIcon) c.MapBearing = ContactBearing(c.Unit, c.Track, c.MissileSymbol);
                c.Selected = manager && manager.CheckIsTarget(c.Unit);
                c.Designated = mode.ShowSelected(manager,c.Unit,c.Selected);
                contacts[i] = c;
            }
            UpdateSearchRange(plane);
        }
    }
}
