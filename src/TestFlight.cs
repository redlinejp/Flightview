using System.Collections;
using System.Linq;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using NuclearOption.SavedMission.Outcomes;
using NuclearOption.SavedMission.Objectives;
using UnityEngine;

namespace Flightview
{
    public sealed partial class FlightviewPlugin
    {
        private IEnumerator StartTestFlight()
        {
            while (MainMenu.State != MainMenu.LoadingState.Loaded || !NetworkManagerNuclearOption.i)
                yield return null;
            const string title = "Tutorial 3 - Targeting and Weapons";
            var key = MissionGroup.Tutorial.GetMissions().FirstOrDefault(k => k.Name == title);
            Mission mission;
            string error;
            if (key.Name != title || !key.TryLoad(out mission, out error))
            {
                Logger.LogError("Could not load the offline test mission " + title);
                yield break;
            }
            var player = mission.aircraft.FirstOrDefault(a => a.playerControlled);
            if (player != null)
            {
                var contact = mission.vehicles.FirstOrDefault(v => !string.IsNullOrEmpty(v.faction) && v.faction != player.faction);
                if (contact != null)
                {
                    var p = contact.globalPosition;
                    player.globalPosition = new GlobalPosition(p.x, p.y + 700, p.z - 2800);
                    player.rotation = Quaternion.LookRotation(new Vector3(0, -.025f, 1));
                }
            }
            for (int i = 0; i < mission.objectives.Count; i++)
            {
                var dialogue = mission.objectives[i] as DialogueBoxSavedObjective;
                if (dialogue != null)
                    mission.objectives[i] = new NoSavedObjective { UniqueName = dialogue.UniqueName, Faction = dialogue.Faction,
                        DisplayName = dialogue.DisplayName, Hidden = dialogue.Hidden, Outcomes = dialogue.Outcomes };
            }
            for (int i = 0; i < mission.outcomes.Count; i++)
                if (mission.outcomes[i] is ShowMessageSavedOutcome)
                    mission.outcomes[i] = new NoSavedOutcome { UniqueName = mission.outcomes[i].UniqueName };
            MissionManager.SetMission(mission, false);
            NetworkManagerNuclearOption.i.StartHost(new HostOptions(SocketType.Offline, GameState.SinglePlayer, mission.MapKey));
            Logger.LogInfo("Requested offline test flight at " + Time.realtimeSinceStartup.ToString("F1") + " seconds.");
            Aircraft local;
            while (!GameManager.GetLocalAircraft(out local) || !local) yield return null;
            local.SetGear(false);
            Logger.LogInfo("Offline test cockpit ready at " + Time.realtimeSinceStartup.ToString("F1") + " seconds.");
        }
    }
}
