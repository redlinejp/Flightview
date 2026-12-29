using UnityEngine;

namespace Flightview
{
    internal sealed partial class FlightHudOverlay
    {
        private static ScopePlan DisplayPlan
        {
            get
            {
                var owner=FlightviewPlugin.Instance;
                return owner && owner.ScopeOptions!=null ? owner.ScopeOptions.Current : ScopePlan.Defaults;
            }
        }
        private ScopeRange ranges;
        private ScopeScale scaleMark;

        private static bool HasChart()
        {
            var map=LevelInfo.i ? LevelInfo.i.LoadedMapSettings : null;
            return map && map.MapSize.x>0 && map.MapSize.y>0 &&
                !float.IsInfinity(map.MapSize.x) && !float.IsInfinity(map.MapSize.y);
        }

        // Called only for a visible hostile icon on the existing contact scan.
        // A stale sensor fix, a general AA rating, or any arbitrary missile
        // flying past the plane is not a reason to move the pilot's scope.
        private static bool IsImmediate(Aircraft pilot,Unit unit,TrackingInfo track)
        {
            var missile=unit as Missile;
            if(missile)
            {
                var warning=pilot.GetMissileWarningSystem();
                return warning && warning.knownMissiles!=null && warning.knownMissiles.Contains(missile);
            }
            if(track!=null && !track.Observed())return false;
            if(unit is Aircraft)return TargetingProvider.TargetingPlayer(unit,pilot);
            if(!(unit is GroundVehicle || unit is Ship) || unit.weaponStations==null)return false;
            foreach(var station in unit.weaponStations)
                if(TargetingProvider.StationTargets(station,pilot))return true;
            return false;
        }

        private bool IsMarked(Contact c)
        {
            return c.Selected || c.Designated || c.Unit==currentMark;
        }

        // Resolve only the icon of an already eligible contact. The live map
        // can replace a definition's glyph, for example for incoming weapons.
        // Never borrow, move or unmask the game's map widget itself.
        private static UnityEngine.Sprite ContactSprite(Contact c,bool course,out bool orient)
        {
            orient=false;
            if(!c.Unit)return null;
            var definition=c.Unit.definition;
            orient=definition ? definition.mapOrient : c.MissileSymbol || c.Unit is Aircraft || c.Unit is Ship;
            if(orient && !course && (c.Unit is Aircraft || c.Unit is Ship || c.Unit is Missile))return null;
            var image=c.MapIcon ? c.MapIcon.iconImage : null;
            if(image && NativeInk.CanShow(image.sprite))return image.sprite;
            if(!definition)return null;
            if(NativeInk.CanShow(definition.mapIcon))return definition.mapIcon;
            // Some structures only supply a relationship-specific HUD sprite.
            orient=false;
            return c.Friendly ? definition.friendlyIcon : c.Hostile ? definition.hostileIcon : null;
        }

        private bool OnScope(Contact c)
        {
            // Sighted structures do not always have a stock map icon. Only
            // expose one when the pilot marked it or the mission supplies it.
            return c.MapIcon || c.ShowTargetLabel || (c.Unit is Building && IsMarked(c));
        }

        // Both views track the same instant, even while the full map is open.
        // This is called once per frame after contact positions are refreshed.
        private void UpdateSearchRange(Aircraft plane)
        {
            if(!(mapDelta>0))return;
            var focus=new ScopeDemand(DisplayPlan);
            var position=plane.transform.position;
            var basis=RadarProjection.From(plane.transform);
            foreach(var c in contacts)
            {
                if(c.Friendly || !OnScope(c))continue;
                bool marked=IsMarked(c);
                if(!marked && !c.ShowTargetLabel && !c.Immediate)continue;
                var delta=c.LocalPosition-position;
                var relative=basis.Relative(delta);
                focus.Track(delta.x,delta.z,relative.x,-relative.y,marked,c.Immediate,c.ShowTargetLabel);
            }
            var own=plane.GlobalPosition();
            foreach(var site in missionTargets.CaptureSites)
                focus.Objective(site.Center.x-own.x,site.Center.z-own.z);
            foreach(var point in missionTargets.Locations)
                focus.Objective(point.x-own.x,point.z-own.z);
            ranges.Advance(focus,mapDelta);
        }

        // The existing 35-unit status row belongs to the movable panel.
        // Putting the bar here leaves the map, contacts and alerts unobstructed.
        private void ScopeHeader(Rect box,bool equipped,bool active,float pixelsPerMeter)
        {
            scaleMark.Set(pixelsPerMeter,box.width,PlayerSettings.unitSystem==PlayerSettings.UnitSystem.Metric);
            float y=box.y-17.5f;
            if(equipped)
            {
                string status=active?"RADAR ON":"RADAR OFF";
                float height=CapHeight(17);
                float limit=Mathf.Min(box.width*.43f,Measure(status,17)*Mathf.Min(1,26/height));
                Text(box.xMin+1f,y-height*.5f,status,17,InstrumentInk,limit);
            }
            if(string.IsNullOrEmpty(scaleMark.Label))return;
            float cap=CapHeight(15);
            float width=Mathf.Min(box.width*.22f,Measure(scaleMark.Label,15)*Mathf.Min(1,24/cap));
            float text=box.xMax-width-1f;
            float end=text-8f;
            float start=end-scaleMark.Width;
            float stroke=Mathf.Max(1.8f,1f/Mathf.Max(.35f,canvasScale*Layout.Transform(currentGroup).Scale));
            // The centres of the end ticks define the distance.
            for(int layer=1;layer>=0;layer--)
            {
                float shift=layer*.9f/Mathf.Max(.6f,canvasScale);
                var ink=layer==1 ? Tint(Color.black,InstrumentInk.a*.78f) : InstrumentInk;
                Sprite("solid",new Rect(start+shift,y-stroke*.5f+shift,end-start,stroke),ink);
                for(int i=0;i<=2;i++)
                {
                    float h=i==1?6:12;
                    Sprite("solid",new Rect(start+scaleMark.Width*(i*.5f)-stroke*.5f+shift,y-h*.5f+shift,stroke,h),ink);
                }
            }
            Text(text,y-cap*.5f,scaleMark.Label,15,InstrumentInk,width);
        }
    }
}
