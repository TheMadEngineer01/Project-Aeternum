using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace InfinityToolkit
{
    // Only query SDKs already initialized by these games. In particular, avoid
    // the Instance/Initialized getters, which can construct a new Unity object.
    internal static class Platform
    {
        const BindingFlags Fields = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        static readonly List<Texture2D> owned = new List<Texture2D>();
        static string account;
        static int iconBytes;
        internal static bool Partial { get; private set; }
        static Type Loaded(string assembly, string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
                if (a.GetName().Name == assembly) return a.GetType(name, true);
            throw new InvalidOperationException();
        }
        static object Call(object receiver, string name, params object[] args)
        {
            Type type = receiver as Type ?? receiver.GetType();
            MethodInfo match = null;
            foreach (MethodInfo method in type.GetMethods(BindingFlags.Public | (receiver is Type ? BindingFlags.Static : BindingFlags.Instance)))
            {
                if (method.Name != name || method.GetParameters().Length != args.Length) continue;
                if (match != null) throw new AmbiguousMatchException();
                match = method;
            }
            if (match == null) throw new MissingMethodException();
            return match.Invoke(receiver is Type ? null : receiver, args);
        }
        static bool Ready(bool steam)
        {
            Type t = Loaded("Assembly-CSharp", steam ? "SteamManager" : "GOGManager");
            object instance = t.GetField("s_instance", Fields).GetValue(null);
            if ((instance as UnityEngine.Object) == null) return false;
            return (bool)t.GetField(steam ? "m_bInitialized" : "m_isInitialized", Fields).GetValue(instance);
        }
        static Type Steam(string suffix) { return Loaded("com.rlabrecque.steamworks.net", "Steamworks.Steam" + suffix); }
        static Type Galaxy { get { return Loaded("GalaxyCSharp", "Galaxy.Api.GalaxyInstance"); } }
        static object Checked(object obj, string method, params object[] args)
        {
            object value = Call(obj, method, args);
            if (Call(Galaxy, "GetError") != null) throw new InvalidOperationException();
            return value;
        }
        static string Identity()
        {
            if (Hub.Project != "Aeternum" && Hub.Project != "Meridian") return null;
            if (Hub.Store != "Steam" && Hub.Store != "GOG") return null;
            bool steam = Hub.Store == "Steam";
            if (!Ready(steam)) return null;
            if (steam)
            {
                if (!(bool)Call(Steam("User"), "BLoggedOn")) return null;
                string app = Call(Steam("Utils"), "GetAppID").ToString();
                if (app != (Hub.Project == "Aeternum" ? "291650" : "560130")) return null;
                string id = Call(Steam("User"), "GetSteamID").ToString();
                return id == "0" ? null : id;
            }
            object user = Checked(Galaxy, "User");
            if (!(bool)Checked(user, "SignedIn") || !(bool)Checked(user, "IsLoggedOn")) return null;
            object owner = Checked(user, "GetGalaxyID");
            if (!(bool)Call(owner, "IsValid")) return null;
            return Call(owner, "ToUint64").ToString();
        }
        internal static bool Current() { return !String.IsNullOrEmpty(account) && Identity() == account; }
        internal static void Clear()
        {
            foreach (Texture2D t in owned) if (t != null) UnityEngine.Object.Destroy(t);
            owned.Clear();
            account = null;
            iconBytes = 0;
            Partial = false;
        }
        static Texture Icon(object stats, string key)
        {
            try
            {
                int handle = (int)Call(stats, "GetAchievementIcon", key);
                if (handle <= 0) return null;
                object[] size = { handle, 0u, 0u };
                if (!(bool)Call(Steam("Utils"), "GetImageSize", size)) return null;
                int w = (int)(uint)size[1], h = (int)(uint)size[2];
                if (w < 1 || w > 256 || h < 1 || h > 256) return null;
                if (iconBytes + w*h*4 > 4194304) return null;
                byte[] rgba = new byte[w*h*4];
                if (!(bool)Call(Steam("Utils"), "GetImageRGBA", handle, rgba, rgba.Length)) return null;
                Color32[] pixels = new Color32[w*h];
                for (int i=0; i<pixels.Length; i++)
                {
                    int j = 4*((h-1-i/w)*w+i%w);
                    pixels[i] = new Color32(rgba[j],rgba[j+1],rgba[j+2],rgba[j+3]);
                }
                Texture2D tex = new Texture2D(w,h,TextureFormat.RGBA32,false);
                owned.Add(tex);
                iconBytes += rgba.Length;
                tex.SetPixels32(pixels);
                tex.Apply(false,true);
                return tex;
            }
            catch (Exception) { return null; }
        }
        // Older Deadfire Galaxy bindings have no enumeration method. Use the
        // game's API keys only to ask Galaxy. Never read challenge completion.
        static List<string> MeridianKeys()
        {
            Type data = Loaded("Assembly-CSharp", "Game.GameData.AchievementGameData");
            Type manager = Loaded("Assembly-CSharp", "Game.ResourceManager");
            var rows = (System.Collections.IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(data));
            foreach (MethodInfo getter in manager.GetMethods(BindingFlags.Public | BindingFlags.Static))
                if (getter.Name == "GetGameDataObjects" && getter.IsGenericMethodDefinition && getter.GetParameters().Length == 1)
                {
                    getter.MakeGenericMethod(data).Invoke(null, new object[] {rows});
                    break;
                }
            List<string> result = new List<string>();
            foreach (object row in rows)
            {
                string key = (string)Call(row,"get_AchievementAPIName");
                if (!String.IsNullOrEmpty(key) && !result.Contains(key)) result.Add(key);
            }
            return result;
        }
        internal static string Read(List<Award> list)
        {
            Clear();
            account = Identity();
            if (String.IsNullOrEmpty(account)) return "The game has no active signed-in platform session.";
            bool steam = Hub.Store == "Steam";
            object stats = steam ? (object)Steam("UserStats") : Checked(Galaxy, "Stats");
            List<string> candidates = null;
            if (!steam && stats.GetType().GetMethod("GetAchievementsNumber") == null)
            {
                if (Hub.Project != "Meridian") return "No Galaxy catalog is available.";
                candidates = MeridianKeys();
                Partial = true;
            }
            uint count = candidates != null ? (uint)candidates.Count :
                steam ? (uint)Call(stats,"GetNumAchievements") : (uint)Checked(stats,"GetAchievementsNumber");
            if (count == 0 || count > 1024) return "The platform returned no reliable catalog.";
            Dictionary<string,bool> keys = new Dictionary<string,bool>();
            for (uint i=0; i<count; ++i)
            {
                string key = candidates != null ? candidates[(int)i] :
                    (string)(steam ? Call(stats,"GetAchievementName",i) : Checked(stats,"GetAchievementName",i));
                if (String.IsNullOrEmpty(key) || keys.ContainsKey(key)) return "The platform catalog is incomplete.";
                keys.Add(key,true);
                object[] state = { key, false, 0u };
                if (steam)
                {
                    if (!(bool)Call(stats,"GetAchievementAndUnlockTime",state)) return "Platform progress is unavailable.";
                }
                else
                {
                    try { Checked(stats,"GetAchievement",state); }
                    catch (Exception) { if (candidates != null) continue; throw; }
                }
                Award award = new Award();
                award.Earned = (bool)state[1];
                uint when = (uint)state[2];
                bool visible = award.Earned || (steam ?
                    (string)Call(stats,"GetAchievementDisplayAttribute",key,"hidden") == "0" :
                    (bool)Checked(stats,candidates == null ? "IsAchievementVisibleWhileLocked" : "IsAchievementVisible",key));
                award.Key=key; award.Hidden=!visible;
                if (visible || steam && Hub.RevealSecrets)
                {
                    award.Name = (string)(steam ? Call(stats,"GetAchievementDisplayAttribute",key,"name") : Checked(stats,"GetAchievementDisplayName",key));
                    award.Description = (string)(steam ? Call(stats,"GetAchievementDisplayAttribute",key,"desc") : Checked(stats,"GetAchievementDescription",key));
                    if (String.IsNullOrEmpty(award.Name)) award.Name = "Name unavailable";
                    if (steam) try { award.Icon = Icon(stats,key); } catch (Exception) { award.Icon=null; }
                }
                else award.Name = "Secret achievement";
                if (award.Earned && when != 0)
                    award.Date = new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(when).ToString("yyyy-MM-dd HH:mm 'UTC'");
                list.Add(award);
            }
            return Current() ? null : "The platform account changed. Reopen to refresh.";
        }
    }
}
