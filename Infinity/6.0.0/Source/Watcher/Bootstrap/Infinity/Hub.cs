using System;
using System.IO;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;

namespace InfinityToolkit
{
    // Read-only eligibility for player-requested creation. Negative counts mean unknown.
    public sealed class AddState
    {
        public int Count = -1;
        public string Block, Context;
        public bool Extra;
    }

    // A short-lived inspection result. No client credentials, write handles or inferred rights.
    public sealed class RewardStatus
    {
        public string Definition, Inventory, History, Action, Note;
    }

    public sealed class Award
    {
        public string Name, Description, Date;
        public bool Earned, Hidden;
        public string Key;
        public Texture Icon;
    }

    public static partial class Hub
    {
        public delegate string AwardQuery(List<Award> records);
        public static AwardQuery Provider;
        public static Action History;
        // Bound by the active game host. Inspection-only hosts omit OpenTools.
        public static Action OpenTools;
        public static Action CloseTools;
        public static Func<bool> ToolsVisible;
        public static Func<bool> MenuReady, InputBlocked, GameFocused;
        public static Func<string,RewardStatus> InspectReward;
        public static Action<string> RewardAction;
        public static Func<string,AddState> CheckAddition;
        public static Action<string[],bool,Action<bool,string>> AddRewards;
        public static Func<string> UndoLabel;
        public static Action<Action<bool,string>> UndoAddition;
        public static Func<string> RestoreLabel;
        public static Action<string,Action<bool,string>> RestoreAddition;
        public static Func<bool> AccountCurrent;
        public static bool Visible { get; private set; }
        public static string Store { get; private set; }
        public static string ExecutableDigest { get; private set; }
        public static string Project { get; private set; }
        public static string Version { get; private set; }
        internal static string Root;
        internal static string Digest(string file)
        {
            using (Stream s = File.OpenRead(file))
            using (SHA256 hasher = SHA256.Create())
                return BitConverter.ToString(hasher.ComputeHash(s)).Replace("-", "").ToLowerInvariant();
        }
        // A different distributor can ship its own player without changing the game's Mono API.
        // A hash match is a reference to the game binaries, never a claim of ownership.
        internal static bool WindowsPlayer(string path)
        {
            using (BinaryReader input = new BinaryReader(File.OpenRead(path)))
            {
                Stream s=input.BaseStream;
                if (s.Length<90 || s.Length>134217728 || input.ReadUInt16()!=0x5a4d) return false;
                s.Position=60;
                long offset=input.ReadUInt32();
                if (offset<64 || offset>s.Length-26) return false;
                s.Position=offset;
                if (input.ReadUInt32()!=0x4550 || input.ReadUInt16()!=0x8664 || input.ReadUInt16()==0) return false;
                s.Position=offset+20;
                int size=input.ReadUInt16();
                return size>=112 && offset+24+size<=s.Length && (input.ReadUInt16()&0x2002)==2 && input.ReadUInt16()==0x20b;
            }
        }
        internal static string[] Identify(string root, string expected)
        {
            string executable = null;
            foreach (string[] r in Retail.Profiles)
            {
                string path = Path.Combine(root, r[5]);
                if (!File.Exists(path)) continue;
                if (executable != null && executable != path) return null;
                executable = path;
            }
            // Some editions ship the x64 Unity player directly, without a launcher.
            bool standalone64=expected=="Imperium" && executable==null && File.Exists(Path.Combine(root,"Tyranny64.exe"));
            if (standalone64) executable=Path.Combine(root,"Tyranny64.exe");
            if (executable==null) return null;
            string hash=Digest(executable);
            string[] match=null;
            string[] reference=null;
            foreach (string[] r in Retail.Profiles)
            {
                if (r[0]==expected && (standalone64 || Path.Combine(root,r[5])==executable)) reference=r;
                if (r[7]!=hash) continue;
                if (standalone64 && r[0]=="Imperium") continue;
                if (r[0]!=expected || Path.Combine(root,r[5])!=executable) return null;
                string known=Path.Combine(root,r[6]);
                return File.Exists(known) && Digest(known)==r[8] ? r : null;
            }
            if (reference==null || !WindowsPlayer(executable)) return null;
            string dll=Path.Combine(root,reference[6]);
            string file=Path.Combine(Path.GetDirectoryName(dll),"Assembly-CSharp-firstpass.dll");
            if (!File.Exists(dll) || !File.Exists(file)) return null;
            string managed=Digest(dll),first=Digest(file);
            foreach (string[] r in Retail.Profiles)
            {
                if (r[0]!=expected || r[8]!=managed || r[9]!=first) continue;
                if (match!=null && (match[2]!=r[2] || match[6]!=r[6])) return null;
                match=r;
            }
            if (match==null) return null;
            string[] local=(string[])match.Clone();
            local[1]="Local"; local[3]=""; local[4]="local-"+managed+"-"+hash;
            local[5]=Path.GetFileName(executable); local[7]=hash;
            return local;
        }
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
        static extern uint GetModuleFileNameW(IntPtr module, StringBuilder file, uint capacity);
        internal static bool PlayerMatches(string root,string[] match,string image,int pointerSize)
        {
            if (pointerSize!=8 || match==null || String.IsNullOrEmpty(image)) return false;
            // GOG's Tyranny.exe is a launcher. Only its verified x64 child hosts Unity.
            bool launcher=match[0]=="Imperium" && match[1]=="GOG";
            string path=Path.GetFullPath(Path.Combine(root,launcher ? "Tyranny64.exe" : match[5]));
            if (!String.Equals(path,image,StringComparison.OrdinalIgnoreCase)) return false;
            return !launcher || (File.Exists(path) && Digest(path)=="8f193e6e2267f45a5e53dd444e0ad15496b0eeb13067824e4fa03e2ab2db6ec1");
        }
        // Called only by the selected loader owner. No game-specific types in this check.
        public static bool Accept(string project)
        {
            try
            {
                string root = Directory.GetParent(Application.dataPath).FullName;
                if (Project != null) return Project == project && Root == root;
                string[] match = Identify(root, project);
                if (match==null) return false;
                var file=new StringBuilder(32768);
                uint size=GetModuleFileNameW(IntPtr.Zero,file,(uint)file.Capacity);
                if (size==0 || size>=file.Capacity || !PlayerMatches(root,match,file.ToString(),IntPtr.Size))
                    return false;
                ExecutableDigest=match[7];
                Project = match[0]; Store = match[1]; Version = match[2]; Root = root;
                return true;
            }
            catch (Exception) { return false; }
        }
        public static void Draw() { if (Project != null) Render(); }
        public static void Line(string id, string name, string text, bool nativeVoiced)
        {
            if (Project != null && !String.IsNullOrEmpty(text)) SpeakLine(id, name, text, nativeVoiced);
        }
        public static void OpenAwards() { if (Project != null) ShowAwards(); }
        public static void Interrupt() { Halt(); }
        public static void Stop()
        {
            Shutdown();
            Provider = null;
            History = null;
            OpenTools = CloseTools = null;
            ToolsVisible = null;
            MenuReady = InputBlocked = GameFocused = null;
            InspectReward = null;
            RewardAction = null;
            CheckAddition = null;
            AddRewards = null;
            UndoLabel = null;
            UndoAddition = null;
            RestoreLabel = null;
            RestoreAddition = null;
            AccountCurrent = null;
            Visible = false;
            ExecutableDigest = Project = Store = Version = Root = null;
        }
        static partial void Render();
        static partial void SpeakLine(string id, string name, string text, bool nativeVoiced);
        static partial void Halt();
        static partial void ShowAwards();
        static partial void Shutdown();
    }
}
