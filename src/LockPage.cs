using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Flightview
{
    internal sealed partial class FlightviewPage
    {
        private MenuSection lockSheet;
        private Button alternateOn,alternateOff,playLock,slowLock;
        private readonly Button[] effects=new Button[3];
        private TMP_Text hudColors,mapColors,effectNote;
        private RectTransform lockSample;
        private float replayStart=-1,replaySpeed=1;

        private void BuildLockSheet(MenuSection page)
        {
            lockSheet=page;
            // Radar and feedback are fields of one saved display plan. Restoring
            // defaults here must not reset the zoom distances or icon style.
            page.Bind(()=>!draftScope.SameFeedback(scope.Current),()=>scope.Save(draftScope),
                ()=>{draftScope=scope.Current;example.PreviewPlan=draftScope;},
                ()=>draftScope=draftScope.WithFeedback(ScopePlan.Defaults.AlternateEnemyColors,ScopePlan.Defaults.Effect),
                SyncFeedback);

            page.Panel("Feedback sample",28,0,750,778);
            page.Text("HUD preview",56,14,690,55,31,MenuKit.Accent);
            page.Text("Each enemy changes independently.",56,82,692,56,28,MenuKit.Muted);
            lockSample=MenuKit.Node(page.Root,"Example targets",55,165,696,226);
            MenuKit.Paint(lockSample,MenuKit.Ink);
            string[] captions={"Unselected","Selected","Locked"};
            for(int i=0;i<3;i++)
                page.Text(captions[i],55+232*i,401,232,59,28,Color.white,TextAlignmentOptions.Center);
            page.Text("Replay a confirmed lock",55,492,695,50,27,MenuKit.Accent);
            playLock=page.Button("Play lock","Preview at full speed",55,561,340,62,()=>Replay(1));
            slowLock=page.Button("Slow lock","Preview at half speed",409,561,342,62,()=>Replay(.5f));
            page.Text("The center stays on the target.\nPreview speed only affects this sample.",55,657,696,94,27,MenuKit.Muted);

            page.Panel("Enemy display",796,0,776,778);
            page.Text("Use alternate enemy colors",823,15,720,56,31,MenuKit.Accent);
            alternateOn=page.Button("Alternate colors on","On",823,85,354,60,()=>ChooseColors(true));
            alternateOff=page.Button("Alternate colors off","Off",1189,85,354,60,()=>ChooseColors(false));
            page.Text("HUD and target list",823,173,720,46,28,Color.white);
            hudColors=page.Text("",823,220,718,83,27,MenuKit.Muted);
            page.Text("Radar and both maps",823,331,720,46,28,Color.white);
            mapColors=page.Text("",823,378,718,83,27,MenuKit.Muted);
            MenuKit.Bar(page.Root,"Lock divider",823,483,720,2,MenuKit.Control);
            page.Text("Lock animation",823,503,720,56,31,MenuKit.Accent);
            effects[0]=page.Button("Shockwave Spin","Spin",823,574,204,62,()=>ChooseEffect(LockEffect.ShockwaveSpin));
            effects[1]=page.Button("Shockwave Diamond Only","Expand",1039,574,311,62,()=>ChooseEffect(LockEffect.ShockwaveDiamondOnly));
            effects[2]=page.Button("Shockwave Off","Off",1362,574,181,62,()=>ChooseEffect(LockEffect.Off));
            effectNote=page.Text("",823,657,716,98,27,MenuKit.Muted);
        }

        private void ChooseColors(bool on)
        {
            draftScope=draftScope.WithFeedback(on,draftScope.Effect);
            SyncFeedback();
        }
        private void ChooseEffect(LockEffect effect)
        {
            draftScope=draftScope.WithFeedback(draftScope.AlternateEnemyColors,effect);
            SyncFeedback();
            Replay(1);
        }
        private void SyncFeedback()
        {
            bool alt=draftScope.AlternateEnemyColors;
            MenuKit.Choose(alternateOn,alt);
            MenuKit.Choose(alternateOff,!alt);
            hudColors.text=alt?"Green means unselected, amber means selected.\nRed means the weapon has confirmed a lock.":
                "Enemy markers use game colors. The target list\nstill shows confirmed locks in red.";
            mapColors.text=alt?"Enemies appear white. Red marks targets you\nneed to destroy for the mission.":
                "Contact icons use Nuclear Option colors,\nincluding the selected target.";
            var effect=draftScope.Effect;
            for(int i=0;i<effects.Length;i++)MenuKit.Choose(effects[i],(int)effect==i);
            effectNote.text=effect==LockEffect.ShockwaveSpin?"One diamond expands and turns clockwise\nfor 0.4 seconds on each new lock.":
                effect==LockEffect.ShockwaveDiamondOnly?"One diamond expands for 0.4 seconds\nwithout turning.":"No flash or pulse on confirmed locks.";
            playLock.interactable=slowLock.interactable=effect!=LockEffect.Off;
            example.PreviewPlan=draftScope;
            replayStart=-1;
            lockSheet.Changed();
        }
        private void Replay(float speed)
        {
            replayStart=Time.unscaledTime;
            replaySpeed=speed;
        }
        private void PaintLockPreview()
        {
            if(!lockSample || !lockSample.gameObject.activeInHierarchy)return;
            float elapsed=replayStart<0?-1:(Time.unscaledTime-replayStart)*replaySpeed;
            FlightHudOverlay.DrawLockSample(ScreenRect(lockSample),draftScope.AlternateEnemyColors,draftScope.Effect,elapsed);
        }
    }
}
