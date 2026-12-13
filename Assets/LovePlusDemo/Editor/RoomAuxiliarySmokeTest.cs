using System;
using System.IO;
using System.Linq;
using LovePlus.Models;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Demo.Editor
{
    public static class RoomAuxiliarySmokeTest
    {
        public static void RunFromCommandLine() => UnityEngine.Debug.Log("RoomAuxiliarySmokeTest_PASS: " +
            Verify(Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, ".."))));

        public static int Verify(string root)
        {
            var document=JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/room_auxiliary_native.json")));
            var count=0;
            foreach(var row in (JArray)document["cases"])
            {
                var state=new LovePlusRoomAuxiliaryState(); state.Select(0);
                state.SetBackgroundVisible((uint)row["visible"]);state.SetDisabled((byte)row["disabled"]);
                state.SetMode((uint)row["mode"]);
                var screens=row["screens"].Values<byte>().ToArray();
                state.SetScreenVisible(0,screens[0]);state.SetScreenVisible(1,screens[1]);
                state.CompleteClone(0);state.CompleteClone(1);
                var args=row["args"].Values<uint>().ToArray();
                switch((uint)row["address"])
                {
                    case 0x1cfea8:state.SetMode(args[0]);break;
                    case 0x1d0448:state.SetScreenVisible(args[0],args[1]);break;
                    case 0x1cedf0:state.SetBackgroundVisible(args[0]);break;
                    case 0x1d0624:state.SetDisabled((byte)args[0]);break;
                    case 0x1cf0d8:state.SetSecondaryScreenMode((int)args[0]);break;
                }
                var expected=row["result"];
                foreach(var write in expected["writes"])
                    if(state.IsVisible((int)write[0])!=((int)write[1]!=0))throw new InvalidDataException("Room aux original visibility differs: "+row);
                if(state.Mode!=(byte)expected["mode"]||state.Disabled!=(byte)expected["disabled"]||state.BackgroundVisible!=(byte)expected["visible"]||
                    state.ScreenFlag(0)!=(byte)expected["screens"][0]||state.ScreenFlag(1)!=(byte)expected["screens"][1])throw new InvalidDataException("Room aux original owner differs.");
                count++;
            }
            foreach(var row in document["palettes"])
            {
                if(LovePlusRoomAuxiliaryData.Palette(new DateTime(2026,(int)row["month"],15,(int)row["hour"],0,0),(uint)row["weather"])!=(int)row["palette"])
                    throw new InvalidDataException("Room auxiliary palette differs.");
                count++;
            }
            return count;
        }
    }
}
