#if BEPINEX
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using NewIEMod.Core;
using UnityEngine;
using Rules = NewIEMod.WatcherCharacterPolicy;

namespace NewIEMod
{
    public static partial class CharacterFeatures
    {
        private static string[] files=new string[0], fieldTexts=new string[11], recipients=new string[0];
        private static string actorName="",destination="Custom/WatcherRules.json",draftSource="Empty draft";
        private static int fileIndex,ruleIndex,actorIndex;
        private static CharacterStatEntry[] draftRules=new CharacterStatEntry[0];
        private static readonly WatcherAreaScan<CharacterStats> eligibleRoster=new WatcherAreaScan<CharacterStats>();
        private static string characterMessage="";
        private static void Command(string title,Action action)
        {
            if (OptionsGui.Button(title)) BepInExOptions.QueueControlsAction(title,()=>{
                try { characterMessage=""; action(); }
                catch (Exception e) { characterMessage=DisplayValue(e.Message); }
            });
        }
        private static void Choice(string label,CharacterSettings selected,Action<CharacterSettings> configure,
                                   bool enabled,Action<CharacterSettings,bool> write)
        {
            var value=OptionsGui.Toggle(enabled,label);
            if (enabled==value) return;
            var edited=selected.Clone(); write(edited,value);
            configure(edited);
        }
        private static void Browse(CharacterSettings s,string dir)
        {
            files=WatcherCharacterFile.Browse(modRoot,dir,s.Format);
            fileIndex=0;
            characterMessage=files.Length==0?"No files with this extension.":files.Length+" files found (up to 256).";
        }
        private static void SelectDraft(CharacterStatEntry row)
        {
            actorName=row.Name??"";
            fieldTexts=row.Attributes.Concat(row.SkillBonuses).Select(n=>n?.ToString(CultureInfo.InvariantCulture)??"").ToArray();
        }
        private static void AddRule()
        {
            var row=new CharacterStatEntry { Name=actorName };
            for (int i=0;i<fieldTexts.Length;i++)
            {
                if (String.IsNullOrWhiteSpace(fieldTexts[i])) continue;
                int value;
                string key=WatcherCharacterFile.Fields[i];
                if (!Int32.TryParse(fieldTexts[i],NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out value))
                    throw new InvalidDataException("Use a whole number for "+key+".");
                typeof(CharacterStatEntry).GetField(key).SetValue(row,value);
            }
            row.Validate();
            var next=draftRules.ToList();
            int index=next.FindIndex(item=>item.Name==row.Name);
            if (index<0) { next.Add(row); index=next.Count-1; }
            else next[index]=row;
            WatcherCharacterFile.Encode(next.ToArray(),CharacterStatFileFormat.RewriteJson);
            draftRules=next.ToArray(); ruleIndex=index;
            characterMessage="Draft updated. Preview before saving to a new file.";
        }
        private static void DraftPanel(CharacterSettings s,bool pending)
        {
            GUILayout.Label("Draft • "+draftSource+" • "+draftRules.Length+" entries. Editing this copy never changes the original.");
            Command("Start an empty draft",()=>{
                draftRules=new CharacterStatEntry[0]; draftSource="Empty draft"; ruleIndex=0; SelectDraft(new CharacterStatEntry());
            });
            Command("Import selected file to draft",()=>{
                if (pending) throw new InvalidOperationException("Select the pending path first.");
                var rows=CharacterStatFile.Load(modRoot,s.StatFilePath,s.Format);
                draftRules=rows; ruleIndex=0; draftSource=DisplayValue(s.StatFilePath);
                SelectDraft(rows.FirstOrDefault()??new CharacterStatEntry());
            });
            if (draftRules.Length>0)
            {
                ModMain.DrawChoice("Draft character",ruleIndex,draftRules.Select(r=>DisplayValue(r.Name)).ToArray(),
                    i=>{ ruleIndex=i; SelectDraft(draftRules[i]); },39502);
                Command("Remove draft rule",()=>{
                    draftRules=draftRules.Where((row,i)=>i!=ruleIndex).ToArray(); ruleIndex=0;
                    SelectDraft(draftRules.FirstOrDefault()??new CharacterStatEntry());
                });
            }
            Command("Choose the Watcher",()=>{
                string native=null;
                if (s.Format==CharacterStatFileFormat.OriginalXml)
                {
                    var watcher=Candidates(s).FirstOrDefault(a=>a && a.GetComponent<Player>()==GameState.s_playerCharacter);
                    if (watcher) native=SafeName(watcher);
                }
                SelectDraft(new CharacterStatEntry { Name=Rules.WatcherName(s.Format,native) });
            });
            Command("Refresh eligible characters",()=>{
                eligibleRoster.Set(Candidates(s)); actorIndex=0;
                if (eligibleRoster.Rows.Length==0) characterMessage="Load a matching campaign to choose a recipient.";
            });
            var roster=eligibleRoster.Rows;
            if (roster.Length>0)
            {
                ModMain.DrawChoice("Recipient",actorIndex,roster.Select(a=>a?DisplayValue(a.Name())+" #"+a.GetInstanceID():"Unavailable").ToArray(),
                    i=>actorIndex=i,39503);
                Command("Copy current base scores",()=>{
                    var target=roster[actorIndex];
                    if (!target || !Campaign(s) || !Candidates(s).Contains(target)) throw new InvalidOperationException("Refresh the recipient list.");
                    var id=Identify(target);
                    SelectDraft(new CharacterStatEntry {Name=id.Player && s.Format==CharacterStatFileFormat.RewriteJson?"Main Character":id.Native,
                        Might=target.BaseMight,Constitution=target.BaseConstitution,Dexterity=target.BaseDexterity,
                        Perception=target.BasePerception,Intellect=target.BaseIntellect,Resolve=target.BaseResolve});
                });
                Command("Match selected recipient by persistent ID",()=>{
                    var target=roster[actorIndex];
                    if (!target || !Campaign(s) || !Candidates(s).Contains(target)) throw new InvalidOperationException("Refresh the recipient list.");
                    var key=PartyEditor.PersistentId(target);
                    if (key==Guid.Empty) throw new InvalidOperationException("No stable actor ID. Use an unambiguous character name.");
                    actorName=WatcherCharacterFile.IdentityPrefix+key.ToString("D");
                    characterMessage="This JSON rule identifies "+DisplayValue(target.Name())+" even after a rename. Remove any overlapping name rule before review.";
                });
            }
            GUILayout.Label("Original XML uses the Watcher's exact name. JSON uses Main Character or @id: followed by a persistent actor ID.");
            actorName=OptionsGui.PathField("Rule name",actorName)??"";
            for (int i=0;i<fieldTexts.Length;i++)
            {
                string key=WatcherCharacterFile.Fields[i];
                if (i==0) GUILayout.Label("Base scores 1–1000. Blank leaves a score unchanged. Extremes can unbalance play.");
                if (i==6) GUILayout.Label("Temporary JSON bonuses −1000 to 1000. Leave blank to omit a bonus.");
                GUILayout.Label(Loc.Text(key));
                fieldTexts[i]=OptionsGui.PathField("Rule "+key,fieldTexts[i]??"")??"";
            }
            Command("Clear override fields",()=>fieldTexts=new string[11]);
            Command("Add or update named rule",AddRule);
            Command("Compare draft and inspect recipients",()=>{
                recipients=MatchReport(s,draftRules,false).Split('\n');
                var compare=new List<string>(recipients);
                compare.Add("Current approved rules");
                compare.AddRange(DescribeImport(new string[0],new int[0][],entries).Split('\n'));
                compare.Add("Draft rules");
                compare.AddRange(DescribeImport(new string[0],new int[0][],draftRules).Split('\n'));
                recipients=compare.ToArray();
            });
            GUILayout.Label("Save as a new file in Custom. Choose a unique name to duplicate or rename a template. Existing files are protected.");
            destination=OptionsGui.PathField("New template path",destination)??"";
            foreach (var format in new[]{CharacterStatFileFormat.RewriteJson,CharacterStatFileFormat.OriginalXml})
                Command(format==CharacterStatFileFormat.RewriteJson?"Export new JSON file":"Export new original XML file",()=>{
                    WatcherCharacterFile.Create(modRoot,destination,format,draftRules);
                    characterMessage="Verified "+DisplayValue(destination)+". Select and review it to activate.";
                });
        }
        private static void DrawCharacterRules(CharacterSettings s,Action<CharacterSettings> configure)
        {
            bool pending=pathEdit!=s.StatFilePath;
            GUILayout.Label("Selected • "+DisplayValue(s.StatFilePath));
            GUILayout.Label(pending?"Pending • "+DisplayValue(pathEdit)+". Use Select file first.":"The displayed path is selected.");
            GUILayout.Label(characterMessage);
            if (WatcherSections.Begin("Browse character files"))
            {
                Command("Browse Custom",()=>Browse(s,"Custom"));
                Command("Browse examples",()=>Browse(s,"Data/Examples"));
                if (files.Length>0)
                {
                    ModMain.DrawChoice("Available files",fileIndex,files.Select(DisplayValue).ToArray(),i=>fileIndex=i,39501);
                    Command("Use path in field",()=>pathEdit=files[fileIndex]);
                }
                Command("Create empty template at selected path",()=>{
                    if (pending) throw new InvalidOperationException("Select the pending path first.");
                    WatcherCharacterFile.Create(modRoot,s.StatFilePath,s.Format,new CharacterStatEntry[0]);
                    characterMessage="Created "+DisplayValue(s.StatFilePath)+".";
                });
            }
            if (WatcherSections.Begin("Import timing and safety"))
            {
                GUILayout.Label(Rules.Summary(s));
                GUILayout.Label("An import can replace the listed base scores across future saves. Unlisted fields and other companions keep their local records.");
                Choice("Require exact names",s,configure,s.ExactNames,(v,b)=>v.ExactNames=b);
                Choice("Apply after completed area or save loads",s,configure,s.AutoApplyAfterLoad,(v,b)=>v.AutoApplyAfterLoad=b);
                if (s.Format==CharacterStatFileFormat.RewriteJson)
                {
                    Choice("Apply to newly started characters",s,configure,s.ImportAtStart,(v,b)=>v.ImportAtStart=b);
                    Choice("Apply on character restoration",s,configure,s.ImportAtRestore,(v,b)=>v.ImportAtRestore=b);
                    Choice("Apply on recruitment",s,configure,s.ImportAtJoin,(v,b)=>v.ImportAtJoin=b);
                    Choice("Apply on summoning",s,configure,s.ImportAtSummon,(v,b)=>v.ImportAtSummon=b);
                    Choice("Enable live skill bonuses",s,configure,s.LiveSkills,(v,b)=>v.LiveSkills=b);
                }
                Command("Limit rules to this campaign",()=>{
                    if (!Loaded) throw new InvalidOperationException("Load the campaign first.");
                    var draft=s.Clone(); draft.Campaign=GameState.s_playerCharacter.SessionID.ToString("D"); configure(draft);
                });
                Command("Allow all compatible saves",()=>{ var draft=s.Clone(); draft.Campaign=""; configure(draft); });
            }
            if (WatcherSections.Begin("Edit a character template")) DraftPanel(s,pending);
            Command("Inspect selected file and recipients",()=>{
                if (pending) throw new InvalidOperationException("Select the pending path first.");
                recipients=MatchReport(s,CharacterStatFile.Load(modRoot,s.StatFilePath,s.Format),false).Split('\n');
            });
            if (recipients.Length>0)
            {
                GUILayout.Label("Last inspection • refresh after changing the file, draft or roster.");
                foreach (string line in recipients) GUILayout.Label(line);
                Command("Read character inspection aloud",()=>InfinityToolkit.Narration.Play(InfinityToolkit.Hub.Root,"",
                    String.Join(". ",recipients)));
                Command("Close inspection",()=>recipients=new string[0]);
            }
            Command("Review and enable selected rules",()=>{
                if (pending) throw new InvalidOperationException("Select the pending path first.");
                var draft=s.Clone(); draft.EnableCustomStats=true; ReviewPolicy(draft);
            });
            Command("Review file and attribute changes",()=>{
                if (pending) throw new InvalidOperationException("Select the pending path first.");
                ReviewImport();
            });
            if (OptionsGui.Button("Open Party editor for one-time changes")) BepInExOptions.RequestCategory("Party editor");
            if (OptionsGui.Button("Review progression")) BepInExOptions.RequestCategory("Progression");
            if (OptionsGui.Button("Review backup options")) BepInExOptions.RequestCategory("Save Management");
        }
        internal static int LiveSkillDelta(CharacterStats actor,CharacterStats.SkillType type)
        {
            int delta=0;
            SkillCalculated(actor,type,ref delta);
            return delta;
        }
    }

    internal static partial class PartyEditor
    {
        private static readonly WatcherAreaScan<string> reserveScan=new WatcherAreaScan<string>();
        private static CharacterStats inspectedRecipient;
        private static string recipientReport="";
        private static int recipientScene;

        private static string DescribeRecipient(CharacterStats target)
        {
            var health=target.GetComponent<Health>();
            var text=new List<string> { target.Name()+" • "+target.CharacterClass+" • Level "+target.Level };
            if (health) text.Add("Health "+Math.Round(health.CurrentHealth)+" / "+Math.Round(health.MaxHealth)+
                " • Endurance "+Math.Round(health.CurrentStamina)+" / "+Math.Round(health.MaxStamina));
            text.Add("Skills • points spent, effective level, contribution from active Toolkit rules.");
            foreach (var skill in new[]{CharacterStats.SkillType.Athletics,CharacterStats.SkillType.Lore,CharacterStats.SkillType.Mechanics,
                CharacterStats.SkillType.Stealth,CharacterStats.SkillType.Survival})
            {
                int points=skill==CharacterStats.SkillType.Athletics ? target.AthleticsSkill :
                    skill==CharacterStats.SkillType.Lore ? target.LoreSkill :
                    skill==CharacterStats.SkillType.Mechanics ? target.MechanicsSkill :
                    skill==CharacterStats.SkillType.Stealth ? target.StealthSkill : target.SurvivalSkill;
                text.Add(Loc.Text(skill.ToString())+" • "+points+" / "+target.CalculateSkill(skill)+" / "+
                    CharacterFeatures.LiveSkillDelta(target,skill).ToString("+0;-0;0"));
            }
            text.Add("Current defenses without an attacker");
            for (int i=0;i<(int)CharacterStats.DefenseType.Count;i++)
            {
                var type=(CharacterStats.DefenseType)i;
                text.Add(type+" • "+target.CalculateDefense(type,null,null,false,false));
            }
            var effects=target.ActiveStatusEffects.Where(e=>e!=null && e.Params!=null).Select(EffectLabel).ToArray();
            text.Add("Effects • "+(effects.Length==0 ? "None" : String.Join(", ",effects)));
            text.Add("Native skill modifiers are included in the effective level. Individual sources, attack-specific accuracy and initiative are unavailable here.");
            return String.Join("\n",text);
        }
        private static void ClearRecipientReport()
        {
            inspectedRecipient=null;
            recipientReport="";
        }
        internal static void DrawRosterGuide()
        {
            if (!WatcherSections.Begin("Return to six")) return;
            var active=PartyMemberAI.OnlyPrimaryPartyMembers.Where(m=>m && m.IsActiveInParty).ToArray();
            GUILayout.Label("Active primary party • "+active.Length+" • animal companions and summons stay separate.");
            GUILayout.Label(Rules.ReturnToSix(active.Length,PartyRosterHooks.Conflict()));
            foreach (var m in active)
            {
                var stats=m.GetComponent<CharacterStats>();
                GUILayout.Label("Slot "+(m.Slot+1)+" • "+(stats?stats.Name():"Unavailable")+(m.Slot>=6?" • expanded slot":""));
            }
            if (OptionsGui.Button("Inspect reserves")) BepInExOptions.QueueControlsAction("Inspect reserves",()=>{
                var rosterView=Resources.FindObjectsOfTypeAll<PartyMemberAI>().Where(m=>m && !m.Secondary && m.gameObject.scene.IsValid() &&
                    !m.IsActiveInParty && PartyMemberAI.IsInPartyList(m,true)).Select(m=>m.GetComponent<CharacterStats>())
                    .Where(a=>a).Select(a=>a.Name()).ToArray();
                reserveScan.Set(rosterView.Length==0 ? new[]{"No loaded reserve members. Check Party Management for the full roster."} : rosterView);
            });
            foreach (var name in reserveScan.Rows) GUILayout.Label("Reserve scan • "+name);
            if (OptionsGui.Button("Request separate party checkpoint"))
                Toolkit.Status(WatcherSaves.Command("Checkpoint")?"Checkpoint requested. Check Save Management for completion.":"Exit combat and load a regular save first.");
            GUILayout.Label("Saved • scores, resources and difficulty. Save preferences retains banter timing. Session protection, targeting, recovery and speed clear on reload or disable.");
            if (OptionsGui.Button("Open shared combat rules")) BepInExOptions.RequestCategory("Combat");
        }
        private static void DrawRecipient(CharacterStats member)
        {
            var party=member.GetComponent<PartyMemberAI>();
            GUILayout.Label((party && party.IsActiveInParty ? "Active" : "Reserve or inactive")+" • "+member.Name()+" • "+
                member.CharacterClass+" • "+member.RemainingSkillPoints+" unspent skill points");
            var portrait=member.GetComponent<Portrait>();
            if (portrait && portrait.TextureSmall) GUILayout.Label(portrait.TextureSmall,GUILayout.MaxWidth(72),GUILayout.MaxHeight(88));
            GUILayout.Label(CharacterFeatures.Conflicts(member));
            if (OptionsGui.Button("Inspect reusable character rules")) BepInExOptions.RequestCategory("Characters");
            if (WatcherSections.Begin("Recipient details"))
            {
                if (member!=inspectedRecipient || recipientScene!=GameState.NumSceneLoads) ClearRecipientReport();
                if (OptionsGui.Button("Inspect skills, health, defenses and effects"))
                    BepInExOptions.QueueControlsAction("Inspect skills, health, defenses and effects",()=>{
                        if (!member || !Eligible(member) || actor!=member) { ClearRecipientReport(); return; }
                        try
                        {
                            recipientReport=DescribeRecipient(member);
                            inspectedRecipient=member;
                            recipientScene=GameState.NumSceneLoads;
                        }
                        catch (Exception ex) { ClearRecipientReport(); Toolkit.Status("Inspection unavailable. "+ex.Message); }
                    });
                if (inspectedRecipient)
                {
                    GUILayout.Label("Snapshot • inspect again after changes.");
                    GUILayout.Label(recipientReport);
                    if (OptionsGui.Button("Read recipient details aloud"))
                        InfinityToolkit.Narration.Play(InfinityToolkit.Hub.Root,"",recipientReport);
                }
                GUILayout.Label("Talents • "+String.Join(", ",member.ActiveTalents.Where(x=>x).Select(t=>t.name)));
                GUILayout.Label("Abilities • "+String.Join(", ",member.ActiveAbilities.Where(x=>x).Select(a=>a.name)));
                GUILayout.Label("Use Session tools → Inspect companion skill and ability budgets for allocated points, effective skills, identity, build transfer and spellbook review.");
                if (OptionsGui.Button("Open Console to review class changes")) BepInExOptions.RequestCategory("Console");
                if (OptionsGui.Button("Review grimoire limits")) BepInExOptions.RequestCategory("Wizard");
            }
        }
    }
}
#endif
