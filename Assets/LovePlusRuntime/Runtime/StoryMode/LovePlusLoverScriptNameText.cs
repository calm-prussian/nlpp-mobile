using System;

namespace LovePlus.Scenario
{
    /// <summary>The calling-name writes of ScriptProcess3f144c/3f30b8.
    /// Missing historical fields remain unavailable; this never changes game state.</summary>
    public static class LovePlusLoverScriptNameText
    {
        public static void Initialize(ScenarioGameState state, LovePlusLoverModeState lover,
            LovePlusPlayerProfile profile, LovePlusFriendMailTextCatalog text,
            Action<int, string> setText, Action<int> unavailable, bool newScope)
        {
            if (state == null || lover == null || profile == null || text == null || setText == null || unavailable == null)
                throw new ArgumentNullException("Script name text needs its actual context and text consumers.");
            InitializeProfileText(state, profile.FamilyName, profile.GivenName, true, true, text, setText, unavailable);
            //Unlike native8, initial slot4 always uses kind0/girl0. It does not
            //read the saved current kind or the daily name-override flag.
            if (LovePlusLoverPlayerNameSession.TryReadPronunciation(state, 0, out var code))
                setText(4, text.ResolvePlayerCallingName(profile.FamilyName, profile.GivenName,
                    profile.FamilyNameReading, profile.GivenNameReading, 0, 0, code));
            else unavailable(4);
            //3f144c never writes slot5. Preserve a produced candidate between
            //stages; a new scope cannot invent unobserved cross-session residue.
            if (newScope) unavailable(5);
            var selected = lover.IsActive ? lover.GirlId : -1;
            if (newScope && selected < 0) unavailable(9);
            for (var girl = 0; girl < 3; girl++)
            {
                if (LovePlusLoverHerNameSession.TryReadName(state, lover, girl, out var name))
                {
                    var value = text.Resolve((ushort)(0x202 + girl), name);
                    setText(6 + girl, value);
                    if (selected == girl) setText(9, value);
                }
                else
                {
                    unavailable(6 + girl);
                    if (selected == girl) unavailable(9);
                }
            }
        }

        //Explicit original pointer presence. A partial portable record is not a
        //null native Player/Profile, and known empty strings remain empty.
        public static void InitializeProfileText(ScenarioGameState state, string family, string given,
            bool? profilePresent, bool? playerPresent, LovePlusFriendMailTextCatalog text,
            Action<int, string> setText, Action<int> unavailable)
        {
            if (text == null || setText == null || unavailable == null) throw new ArgumentNullException();
            if (profilePresent == false) { family = "苗字無し"; given = "名無し"; }
            if (profilePresent.HasValue && family != null) { setText(0, family); setText(2, family); }
            else { unavailable(0); unavailable(2); }
            if (profilePresent.HasValue && given != null) setText(1, given);
            else unavailable(1);
            if (playerPresent == false) setText(3, text.Resolve(0x201, 0));
            else if (playerPresent == true && state != null && LovePlusLoverPlayerNameSession.TryReadFirstPerson(state, out var style))
                setText(3, text.Resolve(0x201, style));
            else unavailable(3);
        }
    }
}
