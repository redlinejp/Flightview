using System;
using System.Collections.Generic;
using UnityEngine;

namespace Flightview
{
    internal sealed partial class FlightHudOverlay
    {
        private static Color Green { get { return HudTheme.Ink; } }
        private static Color Ally { get { return HudTheme.Friend; } }
        private const float WarningHeadingPoints = 24f;
        private static Color Alert { get { return HudTheme.Alert; } }
        private static Color Caution { get { return HudTheme.Warning; } }
        private readonly FlightData data;
        private static readonly string[] RadarLayers = { "sectorRails", "rangeRingLarge", "rangeRingMedium", "rangeRingSmall" };
        private readonly List<string> rows = new List<string>();
        private readonly List<string> counts = new List<string>();
        private WeaponStation displayedStation;
        private int selectedRow;
        private int lastRawAmmo, lastLoaded, lastTotal;
        private Countermeasure displayedCountermeasure;
        private int lowChargeRow = -1, countermeasureRow = -1;
        internal readonly NativeStoreDisplay StoreDisplay;
        private readonly SightCanvas world;
        private Aircraft worldAircraft;
        private Camera worldCamera;
        private int worldFrame = -1;
        private readonly MissionTargets missionTargets = new MissionTargets();
        private bool guidedGravityBomb;

        internal FlightHudOverlay(FlightData source, Transform host)
        {
            data = source;
            StoreDisplay = new NativeStoreDisplay(source, host);
            world = new SightCanvas(host);
            Canvas.preWillRenderCanvases += BeforeHudRender;
        }
        internal void Dispose()
        {
            CockpitAlerts.ReleaseBrakes();
            Canvas.preWillRenderCanvases -= BeforeHudRender;
            world.Dispose();
            StoreDisplay.Dispose();
        }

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
        private float nextSample;
        private string speed, altitude, clock, score;
        private int speedDigit=int.MinValue,altitudeDigit=int.MinValue,lastTime=-1;
        private float tapeSpeed,tapeAltitude;
        private void ReadFlightInstruments(Aircraft plane,bool showClock)
        {
            bool metric=PlayerSettings.unitSystem==PlayerSettings.UnitSystem.Metric;
            tapeSpeed=FlightviewPlugin.Instance.DisplaySpeed(plane)*(metric ? 3.6f : 1.943844f);
            tapeAltitude=plane.transform.position.GlobalY()*(metric ? 1f : 3.28084f);
            int speedNow=Mathf.FloorToInt(tapeSpeed),altitudeNow=(int)tapeAltitude;
            if(speedNow!=speedDigit){speedDigit=speedNow;speed=speedDigit.ToString();}
            if(altitudeNow!=altitudeDigit){altitudeDigit=altitudeNow;altitude=altitudeDigit.ToString();}
            bool physical=PhysicalLayer.Active(plane);
            var aoa=physical ? PhysicalInstruments.Alpha : default(PhysicalInstruments.AirValue);
            var mach=physical ? PhysicalInstruments.Mach : default(PhysicalInstruments.AirValue);
            UpdateAirData(aoa.Text,aoa.Ink,mach.Text,mach.Ink);
            if(!showClock)return;
            // Match the mission clock.
            int now=MissionManager.i ? Mathf.Max(0,(int)(MissionManager.i.MissionTime*100f)) : 0;
            if(now==lastTime)return;
            lastTime=now;
            clock=string.Format("{0:00}:{1:00}:{2:00}",now/6000,now/100%60,now%100);
        }
        private GSample gSample;
        private string chaseFuel, chaseThrottle;
        private int chaseThrottlePercent = -1;
        private float fuelFraction;
        private Color fuelColor;
        private string terrainReading, verticalSpeedReading;
        private Pilot gPilot;
        private float currentG, peakG;
        private bool warning;
        private string warningTypeLine;
        private readonly List<string> warningTypes = new List<string>();
        internal bool Visible;
        private int radarMode;
        internal void CycleRadar() { radarMode = (radarMode + 1) % 3; }

        internal void Reset()
        {
            CockpitAlerts.ReleaseBrakes();
            Visible = false;
            SetWorldView(null, null);
            // Changing cameras temporarily hides the HUD on the same aircraft.
            StoreDisplay.Hide();
            nextSample = 0;
            contacts.Clear();
        }

        internal static Unit Selected(Aircraft plane)
        {
            var weapons = plane.weaponManager;
            if (!weapons) return null;
            var list = weapons.GetTargetList();
            return list != null && list.Count > 0 ? list[0] : null;
        }

        internal static bool SelectedPosition(Aircraft plane, out Vector3 pos)
        {
            return TrackedPosition(plane, Selected(plane), out pos);
        }

        internal static bool TrackedPosition(Aircraft plane, Unit target, out Vector3 pos)
        {
            pos = Vector3.zero;
            UnitMapIcon icon;
            if (!target || !MapContacts.TryGet(target, out icon)) return false;
            pos = MapContacts.Position(icon, MapContacts.Track(icon));
            return true;
        }

        internal void SampleG(Aircraft plane)
        {
            var pilot = plane && plane.pilots != null && plane.pilots.Length > 0 ? plane.pilots[0] : null;
            if (pilot != gPilot) peakG = 0;
            gPilot = pilot;
            if (!pilot) return;
            // GIndicators.Refresh projects the pilot's acceleration onto aircraft up.
            currentG = Vector3.Dot(pilot.GetAccel() + Vector3.up, plane.transform.up);
            peakG = Mathf.Max(currentG, peakG);
        }

        internal void Refresh(Aircraft plane, bool showDamageReadout)
        {
            PresentationTick(plane);
            // The incoming lamp and its first seeker report must not wait for
            // the slower fuel, stores and map sampling interval.
            var threats=plane.GetMissileWarningSystem();
            bool active=threats && threats.IsWarning();
            if(active!=warning)nextSample=0;
            warning=active;
            var cm = plane.countermeasureManager == null ? null : plane.countermeasureManager.GetActiveCountermeasure();
            if (Time.unscaledTime < nextSample && cm == displayedCountermeasure && displayedStation == (plane.weaponManager ? plane.weaponManager.currentWeaponStation : null)) return;
            nextSample = Time.unscaledTime + 0.12f;
            float fuel = plane.GetFuelLevel();
            fuelFraction = fuel;
            chaseFuel = "FUEL " + (fuel * 100f).ToString("F0") + "%";
            // SystemStatusDisplay.OnSetFuel uses the raw fraction and blends its two warning colors below 20%.
            if (fuel < .1f) fuelColor = Alert;
            else if (fuel < .2f) fuelColor = Color.Lerp(Caution, Alert, .5f);
            else if (fuel < .5f) fuelColor = Caution;
            else fuelColor = Green;
            gSample = gPilot ? new GSample(currentG,peakG) : default(GSample);
            terrainReading = "AGL " + UnitConverter.AltitudeReading(plane.radarAlt);
            var cockpitBody = plane.CockpitRB();
            verticalSpeedReading = cockpitBody ? "V/S " + UnitConverter.ClimbRateReading(cockpitBody.linearVelocity.y) : null;
            var hq = plane.NetworkHQ;
            score = hq ? Mathf.RoundToInt(hq.factionScore).ToString("000000") : null;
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
            warningTypeLine=warning ? SeekerTypes(threats) : null;
            displayedCountermeasure = cm;
            UpdateStores(plane, cm, showDamageReadout);
        }

        private string SeekerTypes(MissileWarning threats)
        {
            warningTypes.Clear();
            foreach (var missile in threats.knownMissiles)
            {
                if (!missile || missile.disabled) continue;
                var seeker = missile.GetComponent<MissileSeeker>();
                if (!seeker) continue;
                string type;
                switch (seeker.GetSeekerType())
                {
                    case "IR": type = "IR"; break;
                    case "ARH": case "SARH": type = "RADAR"; break;
                    case "Optical": case "INS / Opt.": type = "OPTICAL"; break;
                    case "ARAD": type = "ANTI-RADIATION"; break;
                    case "Laser": type = "LASER"; break;
                    case "INS": type = "INERTIAL"; break;
                    default: continue;
                }
                if (!warningTypes.Contains(type)) warningTypes.Add(type);
            }
            return warningTypes.Count == 0 ? null : string.Join(" / ", warningTypes.ToArray());
        }

        private static string CountermeasureLabel(Countermeasure cm)
        {
            if (!cm) return "CM";
            if (cm is RadarJammer) return "ECM";
            if (cm is FlareEjector) return "FLR";
            if (cm is ChaffEjector) return "CHF";
            return string.IsNullOrEmpty(cm.displayName) ? "CM" : cm.displayName.ToUpperInvariant();
        }

        private void UpdateStores(Aircraft plane, Countermeasure cm, bool showDamageReadout)
        {
            var current = plane.weaponManager ? plane.weaponManager.currentWeaponStation : null;
            if (displayedStation != current)
            {
                guidedGravityBomb = current != null && TargetingProvider.HasBombGuidance(current.WeaponInfo);
            }
            displayedStation = current;
            rows.Clear();
            counts.Clear();
            selectedRow = -1;
            if (plane.weaponStations != null)
                foreach (var station in plane.weaponStations)
                {
                    if (station == null || !station.WeaponInfo || station.Cargo) continue;
                    if (station == current)
                {
                    selectedRow = rows.Count;
                    lastRawAmmo = station.Ammo;
                    lastLoaded = station.GetAmmoLoaded();
                    lastTotal = station.GetAmmoTotal();
                }
                    string name = station.WeaponInfo.shortName;
                    name = string.IsNullOrEmpty(name) ? station.WeaponInfo.weaponName : name;
                    rows.Add(name);
                    counts.Add(station.GetAmmoReadout());
                }
            lowChargeRow = -1;
            countermeasureRow = rows.Count;
            rows.Add(CountermeasureLabel(cm));
            if (cm is RadarJammer)
            {
                var supply = plane.GetPowerSupply();
                if (supply)
                {
                    float charge = Mathf.Clamp01(supply.GetCharge());
                    counts.Add((100f * charge).ToString("F0") + "%");
                    if (charge < .01f) lowChargeRow = rows.Count - 1;
                }
                else counts.Add("---");
            }
            else counts.Add(cm ? cm.ammo.ToString() : "---");
            if (!showDamageReadout) return;
            var parts = plane.GetAllParts();
            float remaining = 0;
            if (parts != null)
                foreach (var part in parts)
                    if (part && !part.IsDetached()) remaining += Mathf.Clamp(part.hitPoints, 0, 100);
            float damage = parts == null || parts.Count == 0 ? 0 : Mathf.Clamp01(1 - remaining / (parts.Count * 100f));
            rows.Add("DMG");
            counts.Add((damage > 0 ? Mathf.Max(1, Mathf.RoundToInt(100 * damage)) : 0) + "%");
        }

        private void AddContact(Aircraft plane, Unit unit, UnitMapIcon icon, bool friendly)
        {
            var round = unit as Missile;
            if (round && (round.owner == plane || (plane.persistentID != PersistentID.None && round.ownerID == plane.persistentID))) return;
            var weapon = TargetingProvider.RoundWeapon(round);
            var faction = MapContacts.Faction(unit);
            bool missile = round && IsMissileWeapon(weapon);
            bool hostile = faction && faction != plane.NetworkHQ;
            var track = icon ? MapContacts.Track(icon) : null;
            contacts.Add(new Contact { Unit = unit, MapIcon = icon, Track = track,
                LocalPosition = icon ? MapContacts.Position(icon, track) : unit.transform.position,
                MapBearing = icon ? ContactBearing(unit, track, missile) : null, MissionMarkerOnly = !icon, Friendly = friendly,
                Immediate = hostile && icon && IsImmediate(plane,unit,track),
                MissileSymbol = missile,
                AirToAir = missile && TargetingProvider.IsAircraftAirToAir(round, weapon), Hostile = hostile, ShowTargetLabel = !friendly && missionTargets.DestroyMarkers.Contains(unit) });
        }

        internal static bool IsMissileWeapon(WeaponInfo weapon)
        {
            // Nuclear Option also uses Missile for bombs, artillery and unguided rockets.
            return weapon && (weapon.missile || weapon.name == "info_missile_ufo" || weapon.laserGuided);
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

        internal void Draw(Aircraft plane, Camera camera, bool showTopLeft)
        {
            if (!camera || !camera.enabled) return;
            Rect viewport = camera.pixelRect;
            float scale = Mathf.Min(viewport.width / 1920f, viewport.height / 1080f);
            if (scale <= 0) return;
            canvasScale=scale;
            Vector2 origin = new Vector2(viewport.center.x - 960 * scale, Screen.height - viewport.center.y - 540 * scale);
            var matrix = GUI.matrix;
            var color = GUI.color;
            int depth = GUI.depth;
            try
            {
                GUI.depth = 10;
                GUI.matrix = Matrix4x4.TRS(origin, Quaternion.identity, new Vector3(scale, scale, 1));
                instrumentMatrix=GUI.matrix;
                SetLayoutMode();
                var notices=CockpitAlerts.Active(plane,Alert);
                AdvanceWarnings(notices);
                Group(Layout.Wide?Region.Map:Region.Radar);
                DrawRadar(plane);
                Group(Region.Free);
                string weaponHint=FrameWeaponHint(plane);
                ReadFlightInstruments(plane,showTopLeft);
                ReadRoster(plane,origin);
                DisplayFixed(plane,plane.transform,plane.transform.eulerAngles.y,Mathf.Clamp01(plane.GetInputs().throttle),
                    showTopLeft,notices,weaponHint);
            }
            finally { GUI.matrix = matrix; GUI.color = color; GUI.depth = depth; }
        }

        // Keep the selected count in step with the native launch and central cue.
        // The other store rows can keep the slower instrument refresh period.
        private void RefreshSelectedCount(WeaponStation station)
        {
            if (!ShowStores || station == null || station != displayedStation ||
                selectedRow < 0 || selectedRow >= counts.Count) return;
            int loaded = station.GetAmmoLoaded(), total = station.GetAmmoTotal();
            if (lastRawAmmo == station.Ammo && lastLoaded == loaded && lastTotal == total) return;
            lastRawAmmo = station.Ammo;
            lastLoaded = loaded;
            lastTotal = total;
            counts[selectedRow] = station.GetAmmoReadout();
        }

        private void DrawStores(Aircraft plane)
        {
            Rect stats = data.Widgets["weapons"].Rect;
            const float points=22;
            float spacing=Mathf.Max(28,CapHeight(points)+6);
            float bottom = stats.y + 112;
            int capacity = Mathf.Max(1, Mathf.FloorToInt((bottom - 50) / spacing) + 1);
            var mode = FlightviewPlugin.Instance.Targeting; 
            float right = stats.xMax;
            for (int first = 0; first < rows.Count; first += capacity)
            {
                int end = Mathf.Min(first + capacity, rows.Count);
                float names = 0, amounts = 0;
                for (int i = first; i < end; i++)
                {
                    if (i == countermeasureRow)
                    {
                        names = Mathf.Max(names, Measure("ECM", points));
                        amounts = Mathf.Max(amounts, Mathf.Max(Measure("100%", points), Measure("8888", points)));
                    }
                    else
                    {
                        names = Mathf.Max(names, Measure(rows[i], points));
                        amounts = Mathf.Max(amounts, Measure(counts[i], points));
                    }
                }
                amounts=Mathf.Min(amounts,100f);
                float width = Mathf.Min(300f,Mathf.Max(stats.width, Mathf.Min(names, 260) + 16 + amounts));
                float x = right - width;
                bool showMulti=first==0 && selectedRow>=0 && (Example
                    ? sampleGroup==Region.Weapons && samplePoints==WarningHeadingPoints
                    : mode.Multi && mode.Owns(plane,displayedStation));
                float top=bottom-(end-1)*spacing;
                if (showMulti)
                {
                    float labelY=top-Mathf.Max(spacing,CapHeight(WarningHeadingPoints)+6);
                    top=labelY;
                    float span=Mathf.Min(width,Measure("MULTI-LOCK",WarningHeadingPoints));
                    Text(x+(width-span)*.5f,labelY,"MULTI-LOCK",WarningHeadingPoints,Alert,width);
                }
                if(first==0)storeBand=new Rect(x,top,width,bottom-top);
                for (int i = first; i < end; i++)
                {
                    float y = bottom - (end - 1 - i) * spacing;
                    bool selected = i == selectedRow;
                    Color ink = Tint(InstrumentInk, selected ? 1f : .76f);
                    if (selected)
                    {
                        InstrumentArtwork.StoreSelection(new Rect(x - 15f, y - 4f, width + 22f, spacing - 1f), InstrumentInk);
                    }
                    Text(x, y, rows[i], points, ink, width - amounts - 16);
                    Text(right - Mathf.Min(amounts, Measure(counts[i], points)), y, counts[i], points, i == lowChargeRow ? Alert : ink, amounts);
                }
                right = x - 40;
            }
        }

        internal bool Cockpit;
        internal bool ShowForwardCue;

        // Mirror one scale around the HUD center.
        private void DrawLevelGauge(float x, Rect panel, bool left, float fraction, Color color, string label)
        {
            DrawGaugeRail(x,panel,left,0f,fraction,color);
            float direction=left?1f:-1f;
            const float points = 15f;
            Text(x+direction*9f-Mathf.Min(132,Measure(label,points))*.5f,panel.yMax+5f,label,points,color,132);
        }

        private bool DrawPropulsion(Aircraft plane)
        {
            float forward,reverse;
            if(PhysicalLayer.Active(plane))
            {
                PhysicalInstruments.NozzlePose pose;
                bool nozzle=PhysicalInstruments.Nozzle(out pose);
                NativeFlightIndicators.ShowOverlayCaption(nozzle && !string.IsNullOrEmpty(pose.Caption) ? plane : null);
                if(nozzle)
                {
                    Vector2 pivot=new Vector2(1408,434);
                    var color=Tint(InstrumentInk,pose.Alpha);
                    var matrix=GUI.matrix;
                    try
                    {
                        Center("nozzleFrame",pivot,86,86,color);
                        GUIUtility.RotateAroundPivot(pose.Demand,pivot);
                        Center("nozzleCommand",pivot,86,86,Tint(color,.74f));
                        GUI.matrix=matrix;
                        GUIUtility.RotateAroundPivot(pose.Angle,pivot);
                        Center("nozzleNeedle",pivot,86,86,color);
                    }
                    finally { GUI.matrix=matrix; }
                    if(!string.IsNullOrEmpty(pose.Caption))
                        Text(pivot.x-Mathf.Min(116,Measure(pose.Caption,15))*.5f,482,pose.Caption,15,color,116);
                    return true;
                }
                if(!PhysicalInstruments.Fan(plane,out forward,out reverse))return false;
            }
            else
            {
                string caption; Vector2 label; float opacity;
                if(StoreDisplay.NozzleCaption(out caption,out label,out opacity))
                {
                    Text(label.x,label.y-2,caption,15,Tint(InstrumentInk,opacity));
                    return true;
                }
                if(!StoreDisplay.FanReading(out forward,out reverse))return false;
            }
            DrawFanGauge(forward,reverse);
            return true;
        }

        private void DrawFanGauge(float forward,float reverse)
        {
            const float x = 1400f, center = 430f, halfHeight = 50f;
            var rail = new Rect(x, center - halfHeight, 16f, 2f * halfHeight);
            DrawGaugeRail(x, rail, true, .5f, .5f + .5f * (forward - reverse), InstrumentInk);
            string label = forward > .001f ? "FAN FWD" : reverse > .001f ? "FAN REV" : "FAN IDLE";
            Text(x + 8f - Mathf.Min(116,Measure(label, 15f)) / 2f, rail.yMax + 5f, label, 15f, InstrumentInk,116);
        }

        private void DrawGaugeRail(float x, Rect panel, bool left, float origin, float value, Color color)
        {
            InstrumentArtwork.Gauge(x, panel, left, origin, value, color);
        }

        private void ReadoutFrame(string key)
        {
            Rect slot = data.Widgets[key].Rect;
            InstrumentArtwork.Readout(slot,key=="altitudeFrame", InstrumentInk);
        }

        private void StrokeRect(Rect box, float width, Color color)
        {
            Sprite("solid", new Rect(box.xMin, box.yMin, box.width, width), color);
            Sprite("solid", new Rect(box.xMin, box.yMax - width, box.width, width), color);
            Sprite("solid", new Rect(box.xMin, box.yMin + width, width, box.height - 2f * width), color);
            Sprite("solid", new Rect(box.xMax - width, box.yMin + width, width, box.height - 2f * width), color);
        }

        private void DrawCompass(float heading)
        {
            int degree=HudMotion.Heading(heading);
            var compass=data.Widgets["headingTape"].Rect;
            float center=compass.center.x, tapeY=compass.center.y+4f;
            const float halfWidth=HudMotion.TapeHalfWidth;
            const float step=HudMotion.HeadingStep, spacing=HudMotion.TickSpacing;
            // Keep a small font-bearing clearance above the ticks. The atlas
            // cap height and its drop shadow otherwise touch the center mark.
            float textY=Mathf.Min(data.Widgets["headingText"].Rect.y+10f-CapHeight(18)*.5f,
                tapeY-CapHeight(18)-3f);
            int first=Mathf.CeilToInt(heading/step-halfWidth/spacing);
            int last=Mathf.FloorToInt(heading/step+halfWidth/spacing);
            for(int tick=first;tick<=last;tick++){
                float offset=(tick-heading/step)*spacing;
                if(Mathf.Abs(offset)>=halfWidth)continue;
                float x=center+offset;
                bool named=tick%4==0, medium=tick%2==0;
                    InstrumentArtwork.CompassTick(x,tapeY,named,medium,InstrumentInk);
                if(named && HudMotion.ShowBearing(offset) && Mathf.Abs(offset)>(Measure("NE",18)+Measure("000",18))*.5f+5f){
                    string name=Bearings[((tick/4)%8+8)%8];
                    Text(x-Measure(name,18)*.5f,textY,name,18,InstrumentInk);
                }
            }
            string bearing=degree.ToString("000");
            Text(center-Measure(bearing,18)*.5f,textY,bearing,18,InstrumentInk);
        }

        private static readonly string[] Bearings = {"N","NE","E","SE","S","SW","W","NW"};

        private void Tape(string panel,float value,bool right)
        {
            var box=data.Widgets[panel].Rect;
            var tape=new HudMotion.Tape();
            tape.Set(value,!right);
            var saved=GUI.color;
            GUI.color=Tint(InstrumentInk,.5f);
            for(int i=-10;i<=10;i++){
                int mark=tape.Base+i*tape.Minor;
                float y=box.center.y+tape.Offset-i*HudMotion.Tape.Pitch;
                float y0=Mathf.Max(y-1f,box.yMin),y1=Mathf.Min(y+1f,box.yMax);
                if(y0>=y1)continue;
                float width=mark%tape.Major==0 ? 15f : 10f;
                float x=right ? box.center.x : box.center.x-width;
                // Flat 2px tile with straight ends, clipped at the window.
                GUI.DrawTexture(new Rect(x,y0,width,y1-y0),Texture2D.whiteTexture);
            }
            GUI.color=saved;
        }

        private static bool UsesSeeker(WeaponInfo info)
        {
            return info && (info.missile || info.glideBomb || info.laserGuided || info.name == "info_missile_ufo");
        }

        private static bool CurrentMissile(Aircraft plane, WeaponStation station)
        {
            return station != null && UsesSeeker(station.WeaponInfo) && WeaponCues.MissileStation == station &&
                WeaponCues.MissileAircraft == plane && Time.frameCount - WeaponCues.MissileFrame <= 1;
        }

        private string FrameWeaponHint(Aircraft plane)
        {
            var station = plane.weaponManager ? plane.weaponManager.currentWeaponStation : null;
            if (station == null || !station.WeaponInfo) return null;
            if (worldFrame != Time.frameCount || cursorStation != station || plane != worldAircraft)
            {
                readyRows.Clear();
                return null;
            }
            return currentFrameHint;
        }

        private string SnapshotHint(Aircraft plane, WeaponStation station)
        {
            if (station == null || !station.WeaponInfo) return null;
            // The host will not accept another group while this one is leaving.
            if (station.SalvoInProgress && UsesSeeker(station.WeaponInfo))
                return station.GetAmmoTotal() <= 0 ? "EMPTY" : null;
            var arcade = FlightviewPlugin.Instance.Targeting;
            if (arcade.Owns(plane, station))
                return arcade.Status(readyRows);
            if (WeaponCues.MissileAircraft == plane && WeaponCues.MissileStation == station &&
                Time.frameCount - WeaponCues.MissileFrame <= 1 && WeaponCues.EvaluatedTarget && plane.weaponManager.CheckIsTarget(WeaponCues.EvaluatedTarget))
            {
                var info = station.WeaponInfo;
                bool laser = info.name == "Laser_EW1";
                if (!CurrentMissile(plane, station) && !laser) return null;
                string hint = WeaponCues.Hint;
                Seeker seeker;
                if (station.SafetyIsOn(plane)) hint = "SAFE";
                else if (!station.Ready()) hint = station.Ammo <= 0 ? "EMPTY" : "RELOAD";
                if (hint == "SHOOT")
                {
                    var targets = plane.weaponManager.GetTargetList();
                    if (!laser && WeaponCues.GroupEnvelope && targets.Count > 1)
                    {
                        // The stock HUD stores one reference contact for the
                        // entire selection. Follow each settled cursor, in the
                        // original map order, within the loaded group.
                        int limit = Mathf.Min(targets.Count, station.GetAmmoLoaded());
                        for (int i = 0; i < limit; ++i)
                        {
                            var target = targets[i];
                            if (target && !target.disabled && seekers.TryGetValue(target, out seeker) &&
                                seeker.Seen == worldFrame && seeker.Updated == worldFrame &&
                                seeker.Locked && seeker.NativeEligible) readyRows.Add(target);
                        }
                        return readyRows.Count > 0 ? "SHOOT ×" + readyRows.Count : null;
                    }
                    if (!seekers.TryGetValue(WeaponCues.EvaluatedTarget, out seeker) ||
                        seeker.Seen != worldFrame || seeker.Updated != worldFrame || !seeker.Locked || !seeker.NativeEligible) return null;
                    readyRows.Add(WeaponCues.EvaluatedTarget);
                }
                return hint;
            }
            return null;
        }

        private readonly List<Unit> readyRows = new List<Unit>();
        private string currentFrameHint;


        private void Stat(float x, float y, string name, string value)
        {
            Text(x, y, name, 22, InstrumentInk);
            Text(x + Measure(name, 22) + 10, y, value, 22, InstrumentInk);
        }

        private void DrawRadar(Aircraft plane)
        {
            Rect box = data.Widgets["scope"].Rect;
            Vector2 center = data.Widgets["rangeRingLarge"].Rect.center;
            if (radarMode!=0 && HasChart()) { DrawWideMap(plane,LevelInfo.i.LoadedMapSettings); return; }

            Sprite("solid", box, HudTheme.MapBacking);
            if (plane.radar && plane.radar.activated)
            {
                float height = center.y - box.yMin;
                float left = Mathf.Atan2(center.x - box.xMin, height) * Mathf.Rad2Deg;
                float rightLimit = Mathf.Atan2(box.xMax - center.x, height) * Mathf.Rad2Deg;
                DrawRadarSweep(center, box, Mathf.PingPong(Time.time * 75f, left + rightLimit) - left);
            }

            // Only the unrotated backing lives inside an IMGUI clip group.
            // A rotated matrix inside this group also rotates its origin.
            GUI.BeginGroup(box);
            try
            {
                foreach (string slot in RadarLayers)
                {
                    var layer = data.Widgets[slot];
                    Rect r = layer.Rect;
                    if (layer.Sprite != "sector") r.center = center;
                    r.position -= box.position;
                    Sprite(layer.Sprite, r, Tint(InstrumentInk, layer.Alpha));
                }
            }
            finally { GUI.EndGroup(); }

            var basis = RadarProjection.From(plane.transform);
            var position = plane.transform.position;
            float pixels = box.width * .5f / (ranges.Radar>0?ranges.Radar:DisplayPlan.Radar.Far);
            ScopeHeader(box,plane.radar,plane.radar && plane.radar.activated,pixels);
            foreach (var site in missionTargets.CaptureSites)
            {
                Vector2 point = center + basis.Relative(site.Center.ToLocalPosition() - position) * pixels;
                DrawSite(box,point,25f);
            }
            // In a dense group, keep the selected fix visible without moving it.
            for (int pass=0; pass<2; ++pass)
            foreach (var c in contacts)
            {
                if (c.Designated != (pass==1)) continue;
                Vector2 point = center + basis.Relative(c.LocalPosition - position) * pixels;
                DrawRadarContact(c, box, point, basis.Heading, true);
            }
            DrawMapGlyph("mapOwnship",center,20f*MapSymbolScale(false),0,Green);
            DrawScopeFrame(box);
        }

        private void DrawSite(Rect box, Vector2 point, float diameter)
        {
            float span=diameter*RadarProjection.Fit(box,point,diameter*.5f);
            if (span>0) Center("captureBase",point,span,span,Caution);
        }

        private void DrawScopeFrame(Rect box)
        {
            const float thick = 2f, tab = 15f;
            StrokeRect(box, 1.35f, Tint(InstrumentInk, .46f));
            for (int side = 0; side < 4; side++)
            {
                bool right = side % 2 != 0, bottom = side >= 2;
                float x = right ? box.xMax - thick : box.xMin;
                float y = bottom ? box.yMax - thick : box.yMin;
                Sprite("solid", new Rect(right ? box.xMax - tab : x, y, tab, thick), InstrumentInk);
                Sprite("solid", new Rect(x, bottom ? box.yMax - tab : y, thick, tab), InstrumentInk);
            }
        }

        private void DrawRadarSweep(Vector2 center, Rect box, float angle)
        {
            float radians = angle * Mathf.Deg2Rad;
            float dx = Mathf.Sin(radians);
            float side = dx < 0 ? center.x - box.xMin : box.xMax - center.x;
            float dy = Mathf.Cos(radians);
            // Include the half-width of the rotated strip so its outer corner stops at the frame.
            float radius = Mathf.Min((side - dy) / Mathf.Max(.0001f, Mathf.Abs(dx)),
                (center.y - box.yMin - Mathf.Abs(dx)) / dy);
            var saved = GUI.matrix;
            try
            {
                GUI.matrix = saved * Matrix4x4.TRS(center, Quaternion.Euler(0, 0, angle), Vector3.one);
                GUI.color = Tint(InstrumentInk, .55f);
                GUI.DrawTexture(new Rect(-1, -radius, 2, radius), Texture2D.whiteTexture);
            }
            finally { GUI.matrix = saved; }
        }

        internal void SetWorldView(Aircraft plane, Camera camera)
        {
            worldAircraft = plane;
            worldCamera = camera;
            // SetWorldView runs before the new aircraft is sampled. A prior
            // aircraft's canvas must never be exposed by the new warm-up.
            world.Show(plane && camera && plane==presentationOwner);
        }

        private void BeforeHudRender()
        {
            var plane = worldAircraft;
            var camera = worldCamera;
            if (!Visible || !plane || !camera || !camera.enabled || Time.frameCount == worldFrame) return;
            worldFrame = Time.frameCount;
            Rect viewport = camera.pixelRect;
            float scale = Mathf.Min(viewport.width / 1920f, viewport.height / 1080f);
            if (scale <= 0) return;
            canvasScale=scale;
            world.Begin(viewport, scale);
            world.UpdateForwardCue(ShowForwardCue, Quaternion.Inverse(camera.transform.rotation) * plane.transform.rotation);
            UpdateFireControl(plane);
        }

        private void UpdateFireControl(Aircraft plane)
        {
            // The host alone selects, positions and renders each weapon sight. This
            // pass updates the assignments and the separate launch instruction.
            UpdateContactPositions(plane);
            BeginCursors(plane);
            // Resolve the central firing cue from the same frame as the sights.
            readyRows.Clear();
            laserHint=cursorStation!=null && cursorStation.WeaponInfo && cursorStation.WeaponInfo.laserGuided;
            currentFrameHint = SnapshotHint(plane, cursorStation);
            // The native firing interval is not an airborne resupply.
            if (currentFrameHint == "RELOAD" && cursorStation != null && UsesSeeker(cursorStation.WeaponInfo))
                currentFrameHint = cursorStation.GetAmmoTotal() <= 0 ? "EMPTY" : null;
            RefreshSelectedCount(cursorStation);
        }

        private void DrawWideMap(Aircraft plane, MapSettings map)
        {
            Rect box = data.Widgets["wideMap"].Rect;
            if (!(map.MapSize.x > 0 && map.MapSize.y > 0)) return;
            var pos = plane.GlobalPosition();
            float px = Mathf.Min(box.width / map.MapSize.x, box.height / map.MapSize.y);
            Vector2 mapCenter = box.center;
            if (radarMode == 1)
            {
                // Only the regional map is centered on the player.
                // Never show a smaller rendition than the theater overview.
                px = Mathf.Max(px,box.width*.5f/(ranges.Region>0?ranges.Region:DisplayPlan.Region.Middle));
                mapCenter -= new Vector2(pos.x, -pos.z) * px;
            }
            ScopeHeader(box,plane.radar,plane.radar && plane.radar.activated,px);
            GUI.BeginGroup(box);
            try
            {
                var full = new Rect(0, 0, box.width, box.height);
                var dots = data.Widgets["mapBacking"];
                Sprite(dots.Sprite, full, Tint(HudTheme.Colors ? Color.Lerp(Color.black,HudTheme.Colors.MapBackground,.09f) : Color.black, dots.Alpha));
                var sprite = map.MapImage;
                if (sprite && sprite.texture)
                {
                    var size = map.MapSize * px;
                    Rect terrain = new Rect(mapCenter - box.position - size / 2, size);
                    Rect uv = sprite.rect;
                    uv = new Rect(uv.x / sprite.texture.width, uv.y / sprite.texture.height,
                        uv.width / sprite.texture.width, uv.height / sprite.texture.height);
                    GUI.color = Color.white;
                    GUI.DrawTextureWithTexCoords(terrain, sprite.texture, uv);
                }
                Sprite("gridLines", full, Tint(InstrumentInk, data.Widgets["wideMap"].Alpha));
            }
            finally { GUI.EndGroup(); }

            foreach (var site in missionTargets.CaptureSites)
            {
                var point = mapCenter + new Vector2(site.Center.x, -site.Center.z) * px;
                DrawSite(box,point,36f);
            }
            foreach(var location in missionTargets.Locations)
            {
                var point=mapCenter+new Vector2(location.x,-location.z)*px;
                float diameter=27f*RadarProjection.Fit(box,point,13.5f);
                if(diameter>0)Center("mapObjective",point,diameter,diameter,Caution);
            }
            // In a dense group, keep the selected fix visible without moving it.
            for (int pass=0; pass<2; ++pass)
            foreach (var c in contacts)
            {
                if (c.Designated != (pass==1)) continue;
                var position = c.LocalPosition.ToGlobalPosition();
                var point = mapCenter + new Vector2(position.x, -position.z) * px;
                DrawRadarContact(c, box, point, 0, false);
            }
            var own = mapCenter + new Vector2(pos.x, -pos.z) * px;
            float ownSize = 20f * MapSymbolScale(radarMode==2);
            float angle = RadarProjection.From(plane.transform).Heading;
            ownSize *= RadarProjection.Fit(box,own,RadarProjection.RotatedRadius(ownSize,angle));
            DrawMapGlyph("mapOwnship", own, ownSize, angle, InstrumentInk);
            DrawScopeFrame(box);
        }

        private static Color MapColor(bool friendly, bool hostile, bool selected=false)
        {
            var theme = HudTheme.Colors;
            if (theme && selected) return friendly ? theme.MapIconFriendlySelected :
                hostile ? theme.MapIconHostileSelected : theme.MapIconNeutralSelected;
            if (theme) return friendly ? theme.MapIconFriendly : hostile ? theme.MapIconHostile : theme.MapIconNeutral;
            return friendly ? Ally : hostile ? Alert : Green;
        }

        private void DrawRadarContact(Contact c, Rect box, Vector2 point, float referenceHeading, bool compact)
        {
            if (!OnScope(c) || !box.Contains(point)) return;
            bool bearing = c.MapBearing.HasValue;
            float angle = bearing ? c.MapBearing.Value-referenceHeading : 0f;
            if (float.IsNaN(angle) || float.IsInfinity(angle)) { bearing=false; angle=0; }

            bool orient=false;
            var native=DisplayPlan.NativeIcons ? ContactSprite(c,bearing,out orient) : null;
            float stockAngle=orient ? angle : 0;

            // Only the radar and the two Flightview maps use these silhouettes.
            // Never infer a heading on an unobserved contact with no history.
            string symbol;
            float size;
            if (c.MissileSymbol && bearing) { symbol=c.AirToAir?"missileChevron":"mapMissile"; size=13f; }
            else if (c.Unit is Aircraft && bearing) { symbol="mapAir"; size=16f; }
            else if (c.Unit is Ship && bearing) { symbol="mapShip"; size=17f; }
            else if (c.Unit is Missile || c.Unit is Aircraft || c.Unit is Ship)
            { symbol="mapUnknown"; size=13f; angle=0; }
            else { symbol="mapSurface"; size=13f; angle=0; }

            float scale = MapSymbolScale(!compact && radarMode==2);
            float radius = RadarProjection.RotatedRadius(size,angle);
            if(native)radius=Mathf.Max(radius,RadarProjection.RotatedRadius(size,stockAngle));
            if (c.ShowTargetLabel || c.Designated) radius=Mathf.Max(radius,14f);
            scale *= RadarProjection.Fit(box,point,radius*scale);
            if (!(scale > 0)) return;
            var ink=MapColor(c.Friendly,c.Hostile,c.Designated);
            if (c.ShowTargetLabel) Center("mapObjective",point,27f*scale,27f*scale,ink);
            if (c.Designated) Center("mapSelected",point,28f*scale,28f*scale,ink);
            if(native && DrawNativeSymbol(native,point,size*scale,stockAngle,ink))return;
            DrawMapGlyph(symbol,point,size*scale,angle,ink);
        }

        private float MapSymbolScale(bool full)
        {
            // Let the smallest marks survive the handheld's 2/3 scale.
            float compact=Mathf.Clamp01((1f-canvasScale)*3f);
            return full ? .78f+.20f*compact : 1f+.10f*compact;
        }

        private void DrawMapGlyph(string symbol, Vector2 at, float size, float heading, Color ink)
        {
            if (!(size>0)) return;
            if (Mathf.Abs(heading)<.001f) { Center(symbol,at,size,size,ink); return; }
            // Rotate in the instrument's frame, never inside the terrain clip.
            // A single white coverage texture per type keeps headings continuous.
            var saved=GUI.matrix;
            try
            {
                GUI.matrix=saved*Matrix4x4.TRS(at,Quaternion.Euler(0,0,heading),Vector3.one);
                Center(symbol,Vector2.zero,size,size,ink);
            }
            finally { GUI.matrix=saved; }
        }

        private static Color Tint(Color color, float alpha) { color.a *= alpha; return color; }

        private void Center(string name, Vector2 point, float w, float h, Color color)
        {
            Sprite(name, new Rect(point.x - w / 2, point.y - h / 2, w, h), color);
        }

        private void Sprite(string name, Rect rect, Color color)
        {
            var artwork = data.Texture(name);
            // Solid strips are geometry. Symbols keep their native aspect at every scale.
            if (name != "solid") rect=Fit(artwork,rect);
            GUI.color = color;
            GUI.DrawTexture(rect, artwork);
        }

        private void SlotText(string name, string value)
        {
            var w = data.Widgets[name];
            string frame = w.Right ? "altitudeFrame" : "speedFrame";
            // The baseline stays put as digits change. Reserve the inward
            // pointer and use the height of a numeral, not the font line.
            var box = data.Widgets[frame].Rect;
            float available = box.width - box.height*.5f - 8f;
            float width = Measure(value, w.Points);
            float height = CapHeight(w.Points);
            // Clamp a large font to both dimensions. Keep the frame and pointer fixed.
            float fit = Mathf.Min(Mathf.Min(1f,(box.height-6f)/Mathf.Max(1f,height)), available / Mathf.Max(1f, width));
            float middle = height * .5f;
            TMPro.TMP_Character native;
            if (data.Typeface.Character(data.Typeface.Font, '0', out native))
            {
                var m = native.glyph.metrics;
                middle = (m.horizontalBearingY - m.height * .5f) * height / NativeCap((TMPro.TMP_FontAsset)native.textAsset);
            }
            float py = box.center.y + middle * fit - height * (1 + fit) * .5f;
            float px = w.Right ? w.Rect.xMax - width * fit : w.Rect.xMin;
            Text(px, py, value, w.Points, InstrumentInk, Mathf.Min(available,width*fit));
        }

        private float canvasScale=1;
        private float CapHeight(float points)
        {
            // Match the flight viewport when the editor preview itself is smaller.
            return Layout.Cap(currentGroup,points,Example?HudLayout.OutputScale:canvasScale);
        }
        private static float NativeCap(TMPro.TMP_FontAsset font)
        {
            return Mathf.Max(1,font.faceInfo.capLine>0?font.faceInfo.capLine:font.faceInfo.ascentLine);
        }

        private float Measure(string text, float points)
        {
            var font=data.Typeface.Font;
            if(string.IsNullOrEmpty(text)) return 0;
            float width=0, height=CapHeight(points);
            foreach(char c in text) {
                TMPro.TMP_Character glyph;
                if(data.Typeface.Character(font,c,out glyph))
                    width+=glyph.glyph.metrics.horizontalAdvance*height/NativeCap((TMPro.TMP_FontAsset)glyph.textAsset);
            }
            return width;
        }
        private void Text(float x,float y,string text,float points,Color color,float maxWidth=0)
        {
            var font=data.Typeface.Font;
            if(string.IsNullOrEmpty(text)) return;
            float width=maxWidth>0 ? Measure(text,points) : 0;
            float fit=maxWidth>0 && width>maxWidth ? maxWidth/width : 1;
            if(Example && currentGroup==sampleGroup && points==samplePoints)ExampleFit=Mathf.Min(ExampleFit,fit);
            float height=CapHeight(points);
            float baseline=y+height*(1f+fit)*.5f;
            if(collectReadouts)
            {
                float span=maxWidth>0 ? width*fit : Measure(text,points);
                readouts.Add(LayoutBox(currentGroup,new Rect(x-2,baseline-height*fit-2,span+4,height*fit+5)));
            }
            foreach(char c in text) {
                NativeTypeface.Letter l=new NativeTypeface.Letter();
                {
                    TMPro.TMP_Character ch;
                    if(!data.Typeface.Character(font,c,out ch)) continue;
                    var source=(TMPro.TMP_FontAsset)ch.textAsset;
                    var g=ch.glyph; var m=g.metrics; var r=g.glyphRect;
                    float scale=height*fit/NativeCap(source);
                    l.Advance=m.horizontalAdvance*scale;
                    if(r.width>0 && r.height>0) {
                        l.Atlas=data.Typeface.Mask(source,g.atlasIndex);
                        l.Left=m.horizontalBearingX*scale; l.Top=m.horizontalBearingY*scale;
                        l.W=m.width*scale; l.H=m.height*scale;
                        l.Uv=new Rect((float)r.x/l.Atlas.width,(float)r.y/l.Atlas.height,(float)r.width/l.Atlas.width,(float)r.height/l.Atlas.height);
                    }
                }
                if(l.W>0 && l.H>0) {
                    var atlas=l.Atlas;
                    var rect=new Rect(x+l.Left,baseline-l.Top,l.W,l.H);
                    var uv=l.Uv;
                    float offset=.9f/Mathf.Max(.60f,canvasScale);
                    var shadow=new Rect(rect.x+offset,rect.y+offset,rect.width,rect.height);
                    var outline=Tint(Color.black,color.a*.78f);
                    GUI.color=outline; GUI.DrawTextureWithTexCoords(shadow,atlas,uv); GUI.color=color; GUI.DrawTextureWithTexCoords(rect,atlas,uv);
                }
                x+=l.Advance;
            }
        }
    }
}
