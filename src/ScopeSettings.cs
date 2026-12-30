using System;
using BepInEx.Configuration;

namespace Flightview
{
    // This is a display preference. It never changes detection or weapon range.
    internal sealed class ScopeSettings
    {
        private readonly ConfigFile file;
        private readonly ConfigEntry<bool> native,alternate;
        private readonly ConfigEntry<LockEffect> effect;
        private readonly ConfigEntry<float>[] entries=new ConfigEntry<float>[8];
        internal ScopePlan Current {get;private set;}

        internal ScopeSettings(ConfigFile config)
        {
            file=config;
            bool auto=file.SaveOnConfigSet;
            file.SaveOnConfigSet=false;
            try
            {
                native=file.Bind("Radar and maps","Native icons",true,
                    "Use Nuclear Option contact icons on all three Flightview displays.");
                alternate=file.Bind("Radar and maps","Use alternate enemy colors",true,
                    "HUD enemies are green, amber when selected and red on confirmed lock. Flightview maps show enemies in white and active destroy objectives in red.");
                effect=file.Bind("Radar and maps","Lock effect",LockEffect.ShockwaveSpin,
                    "Briefly pulse each confirmed hostile HUD marker. Spin rotates only the expanding diamond.");
                Bind("Radar",0,ScopePlan.Defaults.Radar);
                Bind("Regional map",4,ScopePlan.Defaults.Region);
                Current=new ScopePlan(Read(0),Read(4),native.Value,alternate.Value,effect.Value);
            }
            finally{file.SaveOnConfigSet=auto;}
        }
        private void Bind(string group,int offset,ZoomStops defaults)
        {
            string help="Half the displayed width in km. Keep near < middle < far.";
            entries[offset]=file.Bind(group,"Near km",defaults.Near/1000,help);
            entries[offset+1]=file.Bind(group,"Middle km",defaults.Middle/1000,help);
            entries[offset+2]=file.Bind(group,"Far km",defaults.Far/1000,help);
            entries[offset+3]=file.Bind(group,"Zoom in delay",defaults.Wait,
                "Seconds clear before moving to a closer range (0 to 10). Zooming out starts immediately.");
        }
        private ZoomStops Read(int i)
        {
            return ZoomStops.Read(entries[i].Value,entries[i+1].Value,entries[i+2].Value,entries[i+3].Value,i!=0);
        }
        private void Set(int i,ZoomStops band)
        {
            entries[i].Value=band.Near/1000;
            entries[i+1].Value=band.Middle/1000;
            entries[i+2].Value=band.Far/1000;
            entries[i+3].Value=band.Wait;
        }
        private void Set(ScopePlan plan)
        {
            Set(0,plan.Radar);
            Set(4,plan.Region);
            native.Value=plan.NativeIcons;
            alternate.Value=plan.AlternateEnemyColors;
            effect.Value=plan.Effect;
        }
        internal void Save(ScopePlan plan)
        {
            bool auto=file.SaveOnConfigSet;
            file.SaveOnConfigSet=false;
            try
            {
                Set(plan);
                file.Save();
                Current=plan;
            }
            catch
            {
                Set(Current);
                throw;
            }
            finally{file.SaveOnConfigSet=auto;}
        }
    }
}
