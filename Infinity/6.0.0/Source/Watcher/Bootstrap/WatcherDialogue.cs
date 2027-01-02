using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using NewIEMod.Core;
using OEIFormats.FlowCharts;
using OEIFormats.FlowCharts.Conversations;
using UnityEngine;

namespace NewIEMod
{
    // Observe native evaluations. Never run a dialogue expression or an authored
    // script to build a preview, and never add responses to the game's list.
    internal static class WatcherDialogue
    {
        private const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;
        private static readonly FieldInfo active = typeof(UIConversationManager).GetField("m_ActiveFlowChart", Hidden);
        private static readonly Dictionary<int,string> checks = new Dictionary<int,string>();
        private static readonly HashSet<int> supplied = new HashSet<int>(), changed = new HashSet<int>();
        private static FlowChartPlayer player;
        private static Conversation tree;
        private static int node, rules;
        private static Guid session;
        private static bool expanded, failing;
        private static OwnedPatchSet hooks;
        private static string caption;
        private static readonly string[] modes = { "Game rules", "Lower minimum by one", "Pass single stat checks" };

        private static MethodInfo Hook(string name)
        {
            return typeof(WatcherDialogue).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static);
        }

        private static void Install(bool enabled)
        {
            if (!enabled)
            {
                if (hooks != null && hooks.Active) hooks.Disable();
                Clear();
                return;
            }
            if (active == null || active.FieldType != typeof(FlowChartPlayer)) throw new MissingFieldException("Active dialogue state");
            if (hooks == null) hooks = new OwnedPatchSet("NewIEMod.WatcherResponses",
                new PatchBinding(typeof(FlowChart).GetMethod("PassesConditionals", Hidden, null,
                    new[] {typeof(FlowChartNode),typeof(FlowChartPlayer)},null), postfix: Hook(nameof(Observe))),
                new PatchBinding(typeof(Conversation).GetMethod("GetResponseNodes", new[] { typeof(FlowChartPlayer) }),
                    postfix: Hook(nameof(Listed))));
            if (!hooks.Active) hooks.Enable();
        }
        internal static void Enable() { if (ModMain.Preferences.ShowRequirements) Install(true); }
        internal static void Disable()
        {
            rules = 0; session = Guid.Empty; expanded = false;
            Install(false);
        }
        private static void Clear()
        {
            checks.Clear(); supplied.Clear(); changed.Clear();
            player = null; tree = null; caption = null;
        }
        private static bool Live(FlowChart chart, FlowChartPlayer flow)
        {
            if (failing || !ModMain.Active || !GameState.Instance || !GameState.s_playerCharacter || GameState.IsLoading ||
                !GameState.IsInGameSession || !UIConversationManager.Instance || flow == null || !(chart is Conversation) ||
                !ReferenceEquals(flow.CurrentFlowChart,chart) || !ReferenceEquals(active.GetValue(UIConversationManager.Instance),flow)) return false;
            if (!ReferenceEquals(flow,player) || tree != chart || node != flow.CurrentNodeID)
            {
                Clear(); player=flow; tree=(Conversation)chart; node=flow.CurrentNodeID;
            }
            return true;
        }
        private static bool Defined<T>(string raw, out T value) where T:struct
        {
            return Enum.TryParse<T>(raw,false,out value) && Enum.IsDefined(typeof(T),value) &&
                raw == value.ToString() && !string.IsNullOrEmpty(raw) && char.IsLetter(raw[0]) &&
                raw != "None" && raw != "Count" && raw != "Invalid" && raw != "Undefined" &&
                !raw.EndsWith("_DO_NOT_USE",StringComparison.Ordinal);
        }
        // A deity/order test is not inherently a Watcher test. Never relax a call
        // aimed at the current speaker, an arbitrary actor, or a missing GUID.
        private static bool PlayerReligion(string name, string[] p)
        {
            Guid subject;
            if (!Guid.TryParseExact(p[0],"D",out subject) || subject==Guid.Empty ||
                !string.Equals(p[0],subject.ToString("D"),StringComparison.OrdinalIgnoreCase) ||
                subject!=SpecialCharacterInstanceID.PlayerGuid) return false;
            Religion.Deity god;
            Religion.PaladinOrder order;
            if (name=="Boolean IsDeity(Guid, Deity)") return Defined(p[1],out god);
            return name=="Boolean IsPaladinOrder(Guid, PaladinOrder)" && Defined(p[1],out order) &&
                order!=Religion.PaladinOrder.FrermasMesCancSuolias;
        }
        internal static ConditionalCall SinglePositive(ConditionalExpression expression)
        {
            if (expression?.Components==null || expression.Components.Count!=1 ||
                (expression.Operator!=LogicalOperator.And && expression.Operator!=LogicalOperator.Or)) return null;
            var only=expression.Components[0] as ConditionalCall;
            if (only==null || only.Not || only.Data?.Parameters==null || string.IsNullOrEmpty(only.Data.FullName) ||
                (only.Operator!=LogicalOperator.And && only.Operator!=LogicalOperator.Or)) return null;
            return only;
        }
        internal static bool DirectLink(FlowChartNode origin, FlowChartNode target)
        {
            if (origin?.Links==null || !(target is PlayerResponseNode) || target.NodeID<0 || origin.NodeID==target.NodeID) return false;
            bool found=false;
            foreach (var link in origin.Links)
            {
                if (link==null) return false;
                if (link.ToNodeID!=target.NodeID) continue;
                if (found || link.FromNodeID!=origin.NodeID) return false;
                found=true;
            }
            return found;
        }
        internal static bool CanRelax(string name, string[] p, int mode)
        {
            if (p==null || mode==0 || mode<0 || mode>7) return false;
            int stats=mode & 3;
            if (stats==3) return false;
            if ((mode & 4)!=0 && p.Length==2 &&
                (name=="Boolean IsDeity(Guid, Deity)" || name=="Boolean IsPaladinOrder(Guid, PaladinOrder)"))
                return PlayerReligion(name,p);
            if (p.Length==1 && (mode & 4)!=0)
            {
                CharacterStats.Class cls;
                CharacterStats.Race race;
                CharacterStats.Subrace subrace;
                CharacterStats.Background background;
                CharacterStats.Culture culture;
                switch (name)
                {
                    case "Boolean IsPlayerClass(Class)": return Defined(p[0],out cls) && CharacterStats.IsPlayableClass(cls);
                    case "Boolean IsPlayerRace(Race)": return Defined(p[0],out race) &&
                        (race==CharacterStats.Race.Human || race==CharacterStats.Race.Elf ||
                        race==CharacterStats.Race.Dwarf || race==CharacterStats.Race.Orlan ||
                        race==CharacterStats.Race.Godlike || race==CharacterStats.Race.Aumaua);
                    case "Boolean IsPlayerSubrace(Subrace)": return Defined(p[0],out subrace) &&
                        subrace!=CharacterStats.Subrace.Avian_Godlike && subrace!=CharacterStats.Subrace.Advanced_Construct;
                    case "Boolean IsPlayerBackground(Background)": return Defined(p[0],out background);
                    case "Boolean IsPlayerCulture(Culture)": return Defined(p[0],out culture);
                }
            }
            if (stats==0) return false;
            if (p.Length==2 && name=="Boolean DispositionGreaterOrEqual(Axis, Rank)")
            {
                Disposition.Axis axis;
                Disposition.Rank rank;
                return Defined(p[0],out axis) && Defined(p[1],out rank) && (int)rank>0 &&
                    (stats==2 || (ReputationManager.Instance && ReputationManager.Instance.PlayerDisposition.GetRank(axis)==(int)rank-1));
            }
            int score;
            if (p.Length!=3 || p[1]!="GreaterThanOrEqualTo" || !int.TryParse(p[2],NumberStyles.None,CultureInfo.InvariantCulture,out score) ||
                score<1 || score>100) return false;
            CharacterStats.AttributeScoreType attribute;
            CharacterStats.SkillType skill;
            if (name=="Boolean IsPlayerAttributeScoreValue(AttributeScoreType, Operator, Int32)" && Defined(p[0],out attribute))
                return stats==2 || Conditionals.IsPlayerAttributeScoreValue(attribute,Conditionals.Operator.GreaterThanOrEqualTo,score-1);
            if (name=="Boolean IsPlayerSkillValue(SkillType, Operator, Int32)" && Defined(p[0],out skill))
                return stats==2 || Conditionals.IsPlayerSkillValue(skill,Conditionals.Operator.GreaterThanOrEqualTo,score-1);
            return false;
        }
        private static void Fail(Exception error)
        {
            failing=true; Clear();
            ModMain.FeatureError("dialogue observations",error);
        }
        // Only the isolated base expression is eligible. Conversation's persistence
        // gate remains outside this call, along with speaker and conversation routing.
        private static void Observe(FlowChart __instance, FlowChartNode __0, FlowChartPlayer __1, ref bool __result)
        {
            try
            {
                if (!(__0 is PlayerResponseNode) || !Live(__instance,__1) || __0.Conditionals?.Components==null ||
                    __0.Conditionals.Components.Count==0 || !ReferenceEquals(tree.GetNode(__0.NodeID),__0) ||
                    !DirectLink(tree.GetNode(node),__0)) return;
                var only=SinglePositive(__0.Conditionals);
                bool clear=only!=null;
                bool pass=!__result && clear && rules!=0 && !GameState.Instance.TrialOfIron &&
                    session!=Guid.Empty && session==GameState.s_playerCharacter.SessionID &&
                    CanRelax(only.Data.FullName,only.Data.Parameters.ToArray(),rules);
                string condition = clear ? only.Data.FullName.Split('(')[0].Replace("Boolean ","") + " " +
                    string.Join(" ", only.Data.Parameters.ToArray()) : Loc.Text("Combined or scripted check");
                string verdict = pass ? Loc.Text("Toolkit pass") : __result ? Loc.Text("Met") : Loc.Text("Unmet");
                checks[__0.NodeID]=condition+" · "+verdict;
                if (pass) { changed.Add(__0.NodeID); __result=true; }
                else changed.Remove(__0.NodeID);
            }
            catch(Exception e) { Fail(e); }
        }
        private static string Effects(FlowChartNode answer)
        {
            if (!answer.HasScripts) return Loc.Text("Further effects unknown");
            var list = answer.OnEnterScripts;
            if (list == null || list.Count!=1 || list[0]?.Data==null) return Loc.Text("Scripted effects unknown");
            var call=list[0].Data;
            var p=call.Parameters?.ToArray();
            int n;
            if (call.FullName=="Void SetGlobalValue(String, Int32)" && p!=null && p.Length==2 &&
                int.TryParse(p[1],NumberStyles.Integer,CultureInfo.InvariantCulture,out n))
                return p[0]+" → "+n+" · "+Loc.Text("Further effects unknown");
            if (call.FullName=="Void DispositionAddPoints(Axis, Strength)" && p!=null && p.Length==2)
                return String.Join(" ",p)+" · "+Loc.Text("Further effects unknown");
            return Loc.Text("Scripted effects unknown");
        }
        private static void Listed(Conversation __instance, FlowChartPlayer __0, List<PlayerResponseNode> __result)
        {
            try
            {
                if (__result==null || !Live(__instance,__0)) return;
                var prefs=ModMain.Preferences;
                supplied.Clear();
                foreach(var response in __result) if(response!=null) supplied.Add(response.NodeID);
                // Reserve space for requirements outside the native list before
                // showing optional effect-only lines. Keep the original ordinals.
                const int captionLimit=8;
                int optionalSlots=captionLimit;
                if (prefs.ShowRequirements && prefs.ShowConsequences)
                {
                    foreach (var id in checks.Keys) if (!supplied.Contains(id)) optionalSlots--;
                    foreach (var response in __result)
                        if (response!=null && checks.ContainsKey(response.NodeID)) optionalSlots--;
                }
                var lines=new List<string>();
                int ordinal=0;
                foreach(var response in __result)
                {
                    ordinal++;
                    if (response==null) continue;
                    string text;
                    if (!checks.TryGetValue(response.NodeID,out text) || (!prefs.ShowRequirements && !changed.Contains(response.NodeID))) text="";
                    if (prefs.ShowConsequences && prefs.ShowRequirements)
                    {
                        if (text.Length==0)
                        {
                            if (optionalSlots<=0) continue;
                            optionalSlots--;
                        }
                        text+=(text.Length==0 ? "" : " · ")+Effects(response);
                    }
                    if (!string.IsNullOrEmpty(text)) lines.Add(ordinal+"  "+text);
                }
                if (prefs.ShowRequirements)
                    foreach (var hidden in checks.Where(k=>!supplied.Contains(k.Key)).OrderBy(k=>k.Key))
                        lines.Add(Loc.Text("Outside response list")+" #"+hidden.Key+"  "+hidden.Value);
                caption=String.Join("\n",lines.Take(captionLimit).ToArray());
            }
            catch(Exception e) { Fail(e); }
        }

        internal static void Overlay()
        {
            if (string.IsNullOrEmpty(caption) || !UIConversationManager.Instance || !UIConversationManager.Instance.WindowActive() ||
                !ReferenceEquals(active.GetValue(UIConversationManager.Instance),player) || player.CurrentNodeID!=node ||
                player.CurrentFlowChart!=tree || Screen.width<760 || Screen.height<480) return;
            float w=Mathf.Min(540,Screen.width*.46f);
            var style=new GUIStyle(GUI.skin.box){wordWrap=true,alignment=TextAnchor.UpperLeft,richText=false};
            float h=Mathf.Min(Screen.height*.31f,style.CalcHeight(new GUIContent(caption),w)+8f);
            GUI.Label(new Rect(10,10,w,h),caption,style);
        }
        static string DescribeRules(int choice)
        {
            return Loc.Text(modes[choice & 3]) + "   ·   Identity checks " + ((choice & 4) == 0 ? "Native" : "Relaxed");
        }
        internal static void Draw()
        {
            if (OptionsGui.Button("Conversation checks")) expanded=!expanded;
            if (!expanded) return;
            var prefs=ModMain.Preferences;
            bool show=OptionsGui.Toggle(prefs.ShowRequirements,"Show response requirements");
            if (show!=prefs.ShowRequirements)
            {
                Install(show || rules!=0);
                prefs.ShowRequirements=show; caption=null;
            }
            if (show)
            {
                bool spoilers = OptionsGui.Toggle(prefs.ShowConsequences,"Preview direct consequences (spoilers)");
                if (spoilers != prefs.ShowConsequences) { caption = null; prefs.ShowConsequences = spoilers; }
            }
            if (!GameState.Instance || !GameState.s_playerCharacter || GameState.IsLoading || GameState.Instance.TrialOfIron) return;
            GUILayout.Label(Loc.Text("Only single Watcher checks can change. Combined conditions, companions, payments, quest gates and scripted outcomes use game rules."));
            if (session!=GameState.s_playerCharacter.SessionID) rules=0;
            int proposed=OptionsGui.SelectionGrid("Watcher checks",rules & 3,modes,1);
            if (OptionsGui.Toggle((rules & 4)!=0,"Allow single Watcher identity checks")) proposed|=4;
            GUILayout.Label("Current   ·   " + DescribeRules(rules));
            GUILayout.Label("Temporary changes expire on a session change or Toolkit disable. Other checks remain native.");
            if (proposed==rules) return;
            
            int prior=rules;
            Toolkit.Review("Conversation checks","Watcher checks",DescribeRules(prior),DescribeRules(proposed),
                "Applies to this session. Chosen dialogue can change your save.",()=>rules==prior,
                ()=>{Install(show || proposed != 0);rules=proposed;session=GameState.s_playerCharacter.SessionID;return Loc.Text("Conversation checks");});
        }
    }
}
