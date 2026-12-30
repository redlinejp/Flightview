using System;
using System.Collections.Generic;
using UnityEngine;

namespace Flightview
{
    internal sealed partial class FlightHudOverlay
    {
        private readonly List<string> rows = new List<string>();
        private readonly List<string> counts = new List<string>();
        private WeaponStation displayedStation;
        private int selectedRow;
        private int lastRawAmmo, lastLoaded, lastTotal;
        private Countermeasure displayedCountermeasure;
        private int lowChargeRow = -1, countermeasureRow = -1;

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
                    int ready=Example ? 2 : readyRows.Count;
                    string title=ready>0 ? "MULTI-LOCK ×"+ready : "MULTI-LOCK";
                    if(Measure(title,WarningHeadingPoints)>width)title="MULTI-LOCK";
                    float span=Mathf.Min(width,Measure(title,WarningHeadingPoints));
                    Text(x+(width-span)*.5f,labelY,title,WarningHeadingPoints,Alert,width);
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
    }
}
