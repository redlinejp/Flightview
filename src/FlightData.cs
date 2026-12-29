using System;
using System.Collections.Generic;
using UnityEngine;

namespace Flightview
{
    // Layout coordinates are logical pixels in the mod's 1920 by 1080 canvas.
    internal sealed class FlightData : IDisposable
    {
        internal struct Widget { internal Rect Rect; internal float Points, Alpha; internal bool Right; internal string Sprite; }
        internal readonly Dictionary<string, Widget> Widgets = new Dictionary<string, Widget>();
        internal readonly Dictionary<string, Texture2D> Textures = new Dictionary<string, Texture2D>();
        internal readonly HudLayout Layout = new HudLayout();
        internal Texture2D Texture(string key) { return Textures[key]; }
        internal readonly NativeTypeface Typeface = new NativeTypeface();
        internal readonly float RollTime = .8f, YawTime = 2f, HorizontalFov = 63f;
        internal readonly Vector3 Chase = new Vector3(0, .288f, -2.086f);
        internal readonly Vector3 OrbitPivot = new Vector3(0, -.106f, -.063f);
        internal readonly Vector3 Look = new Vector3(0, .293f, -2.299f), Focus = new Vector3(0, .293f, -1.979f);
        private void Slot(string key, float x, float y, float w, float h, string art = null, float pt = 20, bool right = false, float alpha = 1)
        {
            Widgets.Add(key, new Widget { Rect = new Rect(x,y,w,h), Points = pt, Right = right, Alpha = alpha, Sprite = art });
        }
        internal void Load()
        {
            HudVectors.Create(Textures);
            // Both views share the 16:9 design grid. Keep the central opening clear in chase.
            Slot("attitude",720,340,480,400);
            Slot("headingTape",0,264,1920,128);
            Slot("headingText",935,314,50,0,null,18);
            Slot("speedFrame",613,524.5f,87,31); Slot("altitudeFrame",1219,524.5f,104,31);
            Slot("speed",617,524.5f,90,31,null,22); Slot("altitude",1232,524.5f,90,31,null,22,true);
            Slot("speedTitle",598,493,90,0); Slot("altitudeTitle",1235,493,90,0);
            Slot("airspeedTicks",703,465,30,150);
            Slot("altimeterTicks",1187,465,30,150);
            Slot("flightTime",100,53,480,140,null,22);
            Slot("weapons",1670,700,150,170,null,22);
            Slot("stationPanel",1536,870,324,180);
            Slot("airframe",1631,877,134,124,null,20,false,.15f);
            // NO exposes a single active countermeasure. Center one 12 x 24
            // icon on the Flares container rather than duplicating it.
            Slot("countermeasure",1692,1002,12,24);
            Slot("leftStore",1621,910,16,80);
            Slot("rightStore",1759,910,16,80);
            Slot("releaseInfo",860,396,200,26,null,18);
            Slot("laserCue",860,363,200,26,null,18);
            Slot("scope",100,725,300,300,"solid",20,false,.67f);
            Slot("sectorRails",100,725,300,300,"sector",20,false,.45f);
            float d = 300;
            foreach (string ring in new[] { "Large", "Medium", "Small" })
            {
                Slot("rangeRing" + ring, 250 - d/2, 925 - d/2, d, d, "radarRing" + ring, 20, false, .47f);
                d /= 2;
            }
            Slot("wideMap",100,555,470,470,"gridLines",20,false,.48f);
            Slot("mapBacking",0,0,1,1,"solid",20,false,.8f);
        }
        public void Dispose() {
            foreach(var texture in Textures.Values) UnityEngine.Object.Destroy(texture);
            Textures.Clear(); Typeface.Dispose();
        }
    }
}
