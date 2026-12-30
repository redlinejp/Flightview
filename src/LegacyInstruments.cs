using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace Flightview
{
    internal sealed partial class NativeHud
    {
        // The marker system also uses this canvas in chase. Never set alpha
        // on HUDCanvas, HUDCenter, HMDCenter, or an unknown child of any of them.
        // Leaving the cockpit and entering chase can happen in a single frame.
        // Restore alpha immediately, but let the incoming view reclaim our
        // groups before queuing destruction. Unity can still return a group
        // scheduled for deletion from GetComponent until rendering starts.
        private static readonly HashSet<CanvasGroup> released = new HashSet<CanvasGroup>();

        internal static void ReleaseUnusedGroups()
        {
            if (released.Count == 0) return;
            foreach (var group in released)
                if (group) UnityEngine.Object.Destroy(group);
            released.Clear();
        }

        private sealed class Layer
        {
            private GameObject host;
            private CanvasGroup group;
            private float savedAlpha;
            private bool created;

            internal void Hide(GameObject node)
            {
                if (host != node || !node) Restore();
                if (!node) return;
                if (!host || !group)
                {
                    host = node;
                    group = node.GetComponent<CanvasGroup>();
                    created = !group || released.Remove(group);
                    if (!group) group = node.AddComponent<CanvasGroup>();
                    savedAlpha = group.alpha;
                }
                group.alpha = 0;
            }

            internal void Restore()
            {
                if (group)
                {
                    group.alpha = savedAlpha;
                    if (created) released.Add(group);
                }
                host = null; group = null; created = false;
            }
        }

        internal sealed class LegacyInstruments
        {
            // Direct paths from the flight canvas in the 0.35.4 gameplay scene.
            // Dynamic weapon children and the complete IconLayer stay with CombatHUD.
            private static readonly string[] paths = {
                "TopCenterPanel", "LowerRightPanel", "velocityVector", "missileWarning",
                "HUDCenter/compass", "HUDCenter/pitchCompassCenter", "HUDCenter/waterline",
                "HMDCenter/Speed", "HMDCenter/Altitude", "HMDCenter/Bearing",
                "HMDCenter/ArtificialHorizon", "HMDCenter/TopRightPanel", "HMDCenter/LowerLeftPanel"
            };
            private readonly Layer[] masked=new Layer[paths.Length];
            private readonly Transform[] nodes=new Transform[paths.Length];
            private readonly Layer extras=new Layer();
            private GameObject root;
            private bool activated;
            private Aircraft owner;
            private Transform center,extra;
            private string prefab;
            private bool waitingForPrefab;
            private int count=-1;

            internal LegacyInstruments()
            {
                for(int i=0;i<masked.Length;i++) masked[i]=new Layer();
            }

            internal void Hide(GameObject canvas,bool wake,CombatHUD combat)
            {
                if(!canvas || root!=canvas)
                {
                    Restore();
                    if(!canvas)return;
                    root=canvas;
                    for(int i=0;i<paths.Length;i++)nodes[i]=root.transform.Find(paths[i]);
                    center=root.transform.Find("HUDCenter");
                }
                if(wake && !root.activeSelf){root.SetActive(true);activated=true;}
                if(!wake)activated=false;
                for(int i=0;i<nodes.Length;i++)
                {
                    var node=nodes[i];
                    if(node)masked[i].Hide(node.gameObject);
                    else masked[i].Restore();
                }
                var plane=combat ? combat.aircraft : null;
                if(!ReferenceEquals(owner,plane) || (owner && (!center || waitingForPrefab)))
                {
                    owner=plane;count=-1;extra=null;
                    center=root.transform.Find("HUDCenter");
                    var def=plane ? plane.GetAircraftParameters() : null;
                    waitingForPrefab=plane && def==null;
                    prefab=def!=null && def.HUDExtras ? def.HUDExtras.name+"(Clone)" : null;
                }
                // The game instantiates this prefab as a sibling of the sights.
                // Restrict lookup to direct children, including aircraft with '/' in their name.
                if(center && prefab!=null && (count!=center.childCount || (!extra && !ReferenceEquals(extra,null))))
                {
                    count=center.childCount;extra=null;
                    for(int i=0;i<count;i++)
                    {
                        var child=center.GetChild(i);
                        if(child.name==prefab){extra=child;break;}
                    }
                }
                extras.Hide(extra ? extra.gameObject : null);
            }

            internal void Restore()
            {
                extras.Restore();
                for(int i=0;i<masked.Length;i++){masked[i].Restore();nodes[i]=null;}
                if(activated && root)root.SetActive(false);
                root=null; activated=false; owner=null; center=extra=null; prefab=null;count=-1;waitingForPrefab=false;
            }
        }
    }
}
