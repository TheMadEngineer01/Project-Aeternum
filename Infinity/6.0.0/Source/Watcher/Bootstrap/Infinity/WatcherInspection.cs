using UnityEngine;
using NewIEMod;
using System;

namespace InfinityToolkit
{
    // The in-world shortcut and UMM inspection build have no native Options
    // window. Keep that path recognisably Watcher without loading game patches.
    public static partial class Hub
    {
        static partial void InspectionHeader(ref bool drawn)
        {
            drawn=true;
            if (Event.current.type==EventType.Repaint)
            {
                WatcherTheme.Corners(frame.width,frame.height,20);
                WatcherTheme.DrawIcon(new Rect(28,5,48,24),"Eye");
            }
            GUI.Label(new Rect(82,3,Math.Max(1,frame.width-108),27),
                frame.width>=530 ? "The Watcher's Toolkit   /   IE Mod: Definitive Edition   /   Inspection only" :
                "Watcher   /   Inspection only",titleStyle);
        }

        static partial void InspectionArt(float width)
        {
            if (frame.height<460 || width<110) return;
            float artSize=Math.Min(width-36,Math.Max(80,frame.height-470));
            var box=GUILayoutUtility.GetRect(artSize,artSize);
            if (Event.current.type==EventType.Repaint)
                WatcherTheme.DrawKeep(new Rect(box.x+(box.width-artSize)/2,box.y,artSize,artSize));
        }
    }
}
