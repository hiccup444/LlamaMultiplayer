using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace LlamaCoop
{
    internal sealed partial class Session
    {
        internal Wedding venue;
        readonly Avatars audience=new Avatars();
        bool invited,seated,seatingChanged,leaving;
        string lastLine;
        int lastSpeaker;
        DialogueManager captions;

        void UpdateCeremony()
        {
            if(toAltar!=null)GoToAltar();
            if(!venue || area!="Mini")
            {
                if(invited || seated || leaving)
                {
                    if(mine!=null)WeddingMessage(mine,"end");
                    if(seated && visit!=null && !visit.ended && !visit.IsPartner(Me))WeddingMessage(visit,"leave");
                    ClearInterruption();
                    audience.Clear();
                    mine=visit=null;
                    invited=seated=leaving=false;
                    lastLine=null;
                }
                plugin.ui.Invitation(this);
                return;
            }
            if(clock && clock.freezeClock && !paused)
            {
                clock.freezeClock=false;
                clock.RefreshClockText();
            }
            if(visit!=null)
            {
                if(visit.ended || leaving)
                {
                    if(!SceneTransition.transitionInProgress)LeaveWedding();
                    return;
                }
                if(!seated)
                {
                    SetUpView();
                    seated=true;
                    seatingChanged=true;
                    if(visit.IsPartner(Me))Partner("arrived",id:visit.id);
                    else
                    {
                        bool dating=visit.partner==null?native.Person.datingCharId.Contains(visit.spouse):
                            Together(visit.owner)!=null || Together(visit.partner)!=null;
                        WeddingMessage(visit,"attend",dating?1:0);
                    }
                }
                if(visit.line!=null && (lastLine!=visit.line || lastSpeaker!=visit.speaker))ShowLine();
                if(seatingChanged)SeatGuests(visit);
                Interruption(visit);
                if(visit.IsPartner(Me))plugin.ui.VowChoice(this,visit);
                return;
            }

            var speech=venue.grandpa.dialogueManager;
            if(!venue.spouse || !speech || !speech.dialogueBox.activeInHierarchy || !speech.character)return;
            if(!invited)
            {
                invited=true;
                Appearance();
                var family=venue.audience.Where(a=>a && a.gameObject.activeSelf).Select(a=>a.info.id).ToArray();
                WeddingMessage(new Ceremony{owner=Me,id=System.Guid.NewGuid().ToString("N"),
                    spouse=venue.spouse.info.id,family=family},"invite");
            }
            if(mine==null)return;
            if(seatingChanged)SeatGuests(mine);
            Interruption(mine);
            string text=speech.dialogueText.text;
            if(string.IsNullOrEmpty(text))return;
            var actor=speech.character.GetComponent<MiniGameCharacterMovement>();
            if(!actor || lastLine==text && lastSpeaker==actor.info.id)return;
            if(speech.curDialogue==venue.dialogue[3])questionAt=Unpaused;
            lastLine=text;
            lastSpeaker=actor.info.id;
            WeddingMessage(mine,"line",lastSpeaker,text.Replace("<noparse></noparse>",""));
        }

        void SeatGuests(Ceremony w)
        {
            seatingChanged=false;
            audience.Clear();
            var camera=Camera.main.GetComponent<CameraMovement>();
            if(w==visit && people.TryGetValue(w.owner,out var partner) && !string.IsNullOrEmpty(partner.look))
            {
                if(!w.IsPartner(Me))
                    foreach(var part in hero.transform.Find("PlayerImage").GetComponentsInChildren<SpriteRenderer>(true))
                        part.forceRenderingOff=true;
                if(w.owner!=Me)audience.Seat(this,w.owner,venue.vector2[0]);
                if(w.partner!=null && w.partner!=Me && people.ContainsKey(w.partner))
                    audience.Seat(this,w.partner,venue.vector2[1]);
            }
            bool guests=w.partner!=null || w.seats.Any(key=>key!=null);
            camera.filmUnclamped=guests;
            camera.filmTarget=guests?()=>new Vector2(.4f,.9f):null;
            camera.SnapToTargetNow();

            // The speaker portrait covers most of the left benches.
            var spots=venue.audience.Where(a=>a && !w.family.Contains(a.info.id))
                .Select(a=>a.transform.position).OrderBy(p=>p.y>1 ? 0:p.y>-.5f ? 1:2)
                .ThenBy(p=>p.x<0?1:0).ThenBy(p=>Mathf.Abs(p.x)).ToList();
            // Even a wedding with every NPC has room along the aisle.
            for(int i=0;i<7;i++)spots.Add(new Vector3(i%2==0?-.65f:1.45f,.95f-1.5f*(i/2)));
            for(int i=0;i<w.seats.Count && i<spots.Count;i++)
            {
                var key=w.seats[i];
                if(key!=null && key!=w.walkedOut && people.ContainsKey(key))audience.Seat(this,key,spots[i]);
            }
        }

        // Use the venue and costumes, but never run the vows on a guest's save.
        void SetUpView()
        {
            var camera=Camera.main;
            camera.GetComponent<PixelPerfectCamera>().assetsPPU=12;
            if(venue.exitButton)venue.exitButton.SetActive(false);
            var view=Traverse.Create(venue);
            venue.StartCoroutine((System.Collections.IEnumerator)view.Method("SpringPetals").GetValue());
            Object.FindFirstObjectByType<SoundController>()?.SetBackgroundMusic("MarriageSong");
            hero.canMove=false;
            hero.transform.position=venue.vector2[visit.partner==Me?1:0];
            hero.FaceDirection(Direction.Up);
            camera.GetComponent<CameraMovement>().SnapToTargetNow();
            if(visit.partner==null)
            {
                venue.spouse=venue.characterManager.SpawnMiniGameCharacter(visit.spouse,venue.vector2[1]);
                venue.spouse.gameObject.SetActive(true);
                venue.spouse.FaceDirection(Direction.Up);
            }
            foreach(var a in venue.audience)
            {
                if(!a)continue;
                bool attending=visit.family.Contains(a.info.id);
                a.gameObject.SetActive(attending);
                if(attending)a.FaceDirection(Direction.Up);
            }
            foreach(var actor in new[]{venue.grandpa,venue.spouse})
            {
                if(!actor)continue;
                view.Method("ShowWeddingOutfit",actor).GetValue();
                view.Method("ApplyWeddingPortrait",actor.info).GetValue();
            }
            if(!visit.IsPartner(Me))plugin.ui.LeaveButton(this);
        }

        void ShowLine()
        {
            var actor=visit.partner!=null || venue.grandpa.info.id==visit.speaker?venue.grandpa:
                venue.spouse.info.id==visit.speaker?venue.spouse:
                venue.audience.FirstOrDefault(c=>c && c.info.id==visit.speaker);
            if(!actor)return;
            if(captions && captions.IsDialogueBoxActive())captions.AbortDialog();
            actor.StartDialogue(new Dialogue{sentence=new[]{visit.partner==null?visit.line:Language.Say(visit.line)},portrait=new[]{0},itemId=new List<string>()});
            captions=actor.dialogueManager;
            if(!captions || !captions.IsDialogueBoxActive())return;
            var prompt=captions.dialogueBox.transform.Find("ActionText");
            if(prompt)prompt.gameObject.SetActive(false);
            var friendship=Traverse.Create(captions).Field<TMPro.TextMeshProUGUI>("portraitFriendship").Value;
            if(friendship)friendship.gameObject.SetActive(false);
            lastLine=visit.line;
            lastSpeaker=visit.speaker;
        }

        internal void LeaveWedding()
        {
            if(!Attending || !venue || leaving || SceneTransition.transitionInProgress)return;
            if(visit.IsPartner(Me) && !visit.ended)return;
            leaving=true;
            ClearInterruption();
            if(captions && captions.IsDialogueBoxActive())captions.AbortDialog();
            audience.Clear();
            venue.ClickExit();
        }
    }

    // The guest may have joined halfway through the line.
    [HarmonyPatch(typeof(DialogueManager),"TypeText")]
    static class GuestText
    {
        static void Prefix(ref bool forceInstant)
        {
            if(Plugin.Current?.Attending==true)forceInstant=true;
        }
    }

    [HarmonyPatch(typeof(DialogueManager),"Interact")]
    static class WatchVows
    {
        static bool Prefix() => Plugin.Current?.Attending!=true;
    }
}
