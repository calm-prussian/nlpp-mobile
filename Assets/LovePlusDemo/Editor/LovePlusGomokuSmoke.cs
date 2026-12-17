using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using Object = UnityEngine.Object;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusGomokuSmoke
    {
        public static async void Run()
        {
            try
            {
                var root = Environment.GetEnvironmentVariable("LOVEPLUS_EXTERNAL_CONTENT_ROOT");
                if (File.Exists(Path.Combine(root, "rom-index.json"))) root = Directory.GetParent(root).FullName;
                var mount = LovePlus.Content.LovePlusResources.Mount(root);
                while (mount.MoveNext()) await System.Threading.Tasks.Task.Yield();
                var dir = Path.GetFullPath("Builds/tmp/gomoku");
                Directory.CreateDirectory(dir);
                Verify(dir);
                Debug.Log("GOMOKU_OK");
                EditorApplication.Exit(0);
            }
            catch (Exception ex) { Debug.LogException(ex); EditorApplication.Exit(1); }
        }

        private static void VerifyPractice()
        {
            var journal=new LovePlusGameJournal();
            var brain=journal.brain;
            brain.natural=true;
            var a=journal.adaptation;
            a.mode=2;
            for(int i=0;i<3;i++) a.Record(2,true,3,1,0,0);
            if(a.Adjustment!=0) throw new Exception("Adaptation warmup");
            for(int i=0;i<25;i++) a.Record(2,true,3,1,0,0);
            var copy=journal.Copy();
            if(a.Count!=20 || a.Adjustment>=0) throw new Exception("Adaptation loss trend");
            for(int i=0;i<20;i++) a.Record(1,false,0,0,0,1);
            if(a.Adjustment<=0 || copy.adaptation.Adjustment>=0) throw new Exception("Adaptation isolation");
            int games=0;
            foreach(int rounds in new[]{1,5,10,20})
            {
                var run=new LovePlusGomokuTraining(brain,rounds,2,0,42);
                run.Step();
                if(brain.trainingGames!=games) throw new Exception("Unfinished practice counted");
                for(int i=0;i<rounds*225 && !run.Done;i++) run.Step();
                run.Step();
                games+=rounds;
                if(!run.Done || run.Wins+run.Draws+run.Losses!=rounds ||
                    brain.trainingGames!=games || brain.games!=0 || journal.recent.Count!=0 ||
                    journal.wins+journal.losses+journal.draws!=0 || a.Count!=20)
                    throw new Exception("Practice settlement");
            }
            if(brain.experience[4]!=games || brain.requests!=0)
                throw new Exception("Quarter experience or coach leak");
            var board=new LovePlusGomoku();
            var rng=new System.Random(17);
            var humanBrain=new LovePlusGomokuBrain{natural=true,coach=true};
            board.Play(112);
            board.Play(board.Reply(rng,2,0,humanBrain));
            board.UndoPair();
            for(int i=0;i<225 && board.Result==0;i++)
            {
                int cell=board.Turn==1?board.Choose(rng,2,0):board.Reply(rng,2,0,humanBrain);
                board.Play(cell);
            }
            var humanLog=new LovePlusGameJournal{brain=humanBrain};
            humanLog.Finish(board,false,DateTime.Now,20,1);
            if(humanBrain.experience[4]!=4 || humanBrain.games!=1)
                throw new Exception("Undo failed to remove only its own sample");
            var shortGame=new LovePlusGomoku();
            shortGame.Play(112);
            shortGame.Play(shortGame.Reply(rng,2,0,humanBrain));
            humanLog.Finish(shortGame,true,DateTime.Now,1,0);
            if(humanBrain.games!=1) throw new Exception("Early resignation counted");
        }

        public static void VerifyReview()
        {
            LovePlusGomoku Game(params int[] moves)
            {
                var g=new LovePlusGomoku();
                foreach(int p in moves) if(!g.Play(p)) throw new Exception("review fixture");
                return g;
            }
            var win=Game(105,0,106,1,107,2,108,50,109);
            if(!win.ReviewGame(false,0).Note.Contains("改下5列8行") ||
               !Game(106,0,107,1,108,2,109,50,110).ReviewGame(false,0).Note.Contains("2 个连五点") ||
               !Game(105,0,106,1,107,2,108,3,180,50,109).ReviewGame(false,0).Note.Contains("先连五"))
                throw new Exception("review tactics");
            var log=new LovePlusGameJournal {memories=true,recordMoves=false};
            var white=Game(0,106,1,107,2,108,20,109,30,110);
            void CheckKeyPly(LovePlusGomoku game,int expected)
            {
                if(game.ReviewGame(false,0).KeyPly!=expected ||
                   !LovePlusGomokuReplay.TryOpen(game.Encode(),out var replay) || replay.Highlight!=expected)
                    throw new Exception($"Expected review and replay key ply {expected} for {game.Encode()}");
            }
            CheckKeyPly(Game(106,0,107,1,108,2,109,50,110),7);
            CheckKeyPly(win,8);
            CheckKeyPly(Game(106,0,107,1,108,2,180,3,109,50,110),10);
            CheckKeyPly(white,8);
            // 108 forces 109, then 123 creates an open four vertically.
            CheckKeyPly(Game(105,0,106,2,107,4,93,6,78,8,108,109,123,10,138),11);
            for(int i=0;i<3;i++) log.Finish(white,false,DateTime.Now,10,0);
            if(log.RecentForm().Title=="还在观察" || !log.Welcome(0).Contains("连赢")) throw new Exception("review streak");
            log.recent.RemoveAt(0);
            if(log.RecentForm().Title!="还在观察") throw new Exception("review removal");
            log.Finish(Game(0),true,DateTime.Now,5,0);
            log.Finish(win,false,DateTime.Now,10,0,true);
            if(log.RecentForm().Games!=2 || log.Welcome(0).Contains("连赢")) throw new Exception("review exclusion");
            log.memories=false;
            if(log.RecentForm().Games!=0) throw new Exception("review disabled");
        }

        public static void VerifyTeaching()
        {
            LovePlusGomoku FinishFixture(bool resigned=false)
            {
                var game=new LovePlusGomoku();
                foreach(int move in new[]{105,0,106,1,107,2,108,50})
                    if(!game.Play(move)) throw new Exception("Teaching fixture");
                if(!resigned && !game.Play(109)) throw new Exception("Teaching fixture win");
                return game;
            }

            var log=new LovePlusGameJournal();
            log.brain.natural=true;
            var game=FinishFixture();
            var review=log.Finish(game,false,DateTime.Now,20,0);
            if(!review.CanTeach || review.TeachingPly!=8 || string.IsNullOrWhiteSpace(review.Lesson) ||
               log.brain.experience[1]<=0)
                throw new Exception("Growth review should learn from a missed block and offer to teach it");

            string history=game.Encode();
            int result=game.Result, turn=game.Turn;
            var cells=new int[LovePlusGomoku.Side*LovePlusGomoku.Side];
            for(int i=0;i<cells.Length;i++) cells[i]=game[i];
            var settled=log.Copy();
            bool SameWeights(LovePlusGameJournal before)
            {
                for(int i=0;i<before.brain.weights.Length;i++)
                    if(log.brain.weights[i]!=before.brain.weights[i]) return false;
                return true;
            }

            if(game.Teach(review,7,109,out _) || game.Teach(review,8,51,out _) ||
               game.Teach(review,8,108,out _) || !SameWeights(settled))
                throw new Exception("Teaching accepted a wrong ply, wrong cell or occupied cell");
            if(!game.Teach(review,8,109,out var feedback) || string.IsNullOrWhiteSpace(feedback) || SameWeights(settled))
                throw new Exception("Teaching should update weights for a valid block");
            var taught=log.Copy();
            if(game.Teach(review,8,109,out _) || !SameWeights(taught))
                throw new Exception("Teaching accepted the same position twice");
            if(game.Encode()!=history || game.Result!=result || game.Turn!=turn ||
               log.wins!=settled.wins || log.losses!=settled.losses || log.draws!=settled.draws ||
               log.recent.Count!=settled.recent.Count || log.scoresheets.Count!=settled.scoresheets.Count ||
               log.brain.games!=settled.brain.games)
                throw new Exception("Teaching changed the board or settled game record");
            for(int i=0;i<cells.Length;i++)
                if(game[i]!=cells[i]) throw new Exception("Teaching changed a stone");

            void CheckExcluded(bool growth,bool resigned,bool assisted)
            {
                var excludedLog=new LovePlusGameJournal();
                excludedLog.brain.natural=growth;
                var excludedGame=FinishFixture(resigned);
                var excludedReview=excludedLog.Finish(excludedGame,resigned,DateTime.Now,20,0,assisted);
                if(excludedReview.CanTeach || excludedGame.Teach(excludedReview,8,109,out _))
                    throw new Exception("Classic, assisted or resigned game allowed teaching");
            }
            CheckExcluded(false,false,false);
            CheckExcluded(true,false,true);
            CheckExcluded(true,true,false);
        }

        public static void VerifyRegret()
        {
            LovePlusGomoku Game(params int[] moves)
            {
                var game=new LovePlusGomoku();
                foreach(int move in moves)
                    if(!game.Play(move)) throw new Exception("Regret fixture");
                if(game.Count<7 || game.Turn!=2 || game.Result!=0)
                    throw new Exception("Regret fixture must precede a white move");
                return game;
            }

            var beginner=new LovePlusGomokuBrain {natural=true,tier=1};
            var trained=beginner.Copy();
            for(int i=0;i<trained.experience.Length;i++) trained.experience[i]=160;
            var expert=beginner.Copy();
            expert.tier=4;

            var defense=Game(105,52,106,100,107,201,108);
            var attack=Game(20,106,52,107,201,108,180);
            var gap=Game(106,52,108,201,109,20,180);
            if(attack.AssessRegret(60,beginner,2,0).Chance<=0 ||
               attack.AssessRegret(109,beginner,2,0).Chance!=0 ||
               gap.AssessRegret(60,beginner,2,0).Chance<=0 ||
               gap.AssessRegret(107,beginner,2,0).Chance!=0)
                throw new Exception("Regret double winning points");
            var easy=Game(105,52,106,100,107,201,108);
            int relaxed=easy.RequestedReply(new System.Random(1),false);
            if(easy.AssessRegret(relaxed,beginner,2,0).Chance!=0)
                throw new Exception("Deliberate concession");
            string history=defense.Encode();
            var cells=new int[LovePlusGomoku.Side*LovePlusGomoku.Side];
            for(int i=0;i<cells.Length;i++) cells[i]=defense[i];

            var missedBlock=defense.AssessRegret(180,beginner,2,0);
            var missedWin=Game(105,0,106,1,107,2,108,3,188).AssessRegret(109,beginner,2,0);
            if(!(missedBlock.Chance>0 && missedBlock.Chance<=1) || string.IsNullOrWhiteSpace(missedBlock.Reason) ||
               !(missedWin.Chance>0 && missedWin.Chance<=1) || string.IsNullOrWhiteSpace(missedWin.Reason))
                throw new Exception("Regret should identify a missed win or a unique block");

            if(defense.AssessRegret(109,beginner,2,0).Chance!=0 ||
               Game(106,52,107,100,108,201,109).AssessRegret(105,beginner,2,0).Chance!=0 ||
               Game(112,18,80,44,149,176,211).AssessRegret(180,beginner,2,0).Chance!=0)
                throw new Exception("Regret should ignore correct, unavoidable and quiet moves");

            if(!(defense.AssessRegret(180,trained,2,0).Chance>missedBlock.Chance) ||
               !(defense.AssessRegret(180,expert,2,0).Chance>missedBlock.Chance))
                throw new Exception("Regret should increase with growth and skill");
            float second=defense.AssessRegret(180,beginner,2,1).Chance;
            float third=defense.AssessRegret(180,beginner,2,2).Chance;
            if(second==missedBlock.Chance || third==missedBlock.Chance || second==third)
                throw new Exception("Regret should vary between partners");

            if(defense.Encode()!=history || defense.Result!=0 || defense.Turn!=2)
                throw new Exception("Regret changed game state");
            for(int i=0;i<cells.Length;i++)
                if(defense[i]!=cells[i]) throw new Exception("Regret changed a stone");
        }

        public static void VerifyHabits()
        {
            var log=new LovePlusGameJournal {recordMoves=false,memories=false};
            var b=log.brain;
            b.natural=true;
            void Finish(bool assisted=false,bool resigned=false,bool vertical=false)
            {
                var g=new LovePlusGomoku();
                g.Play(224);g.Play(5);g.UndoPair();
                foreach(int move in vertical?new[]{0,1,15,2,30,3,45,4,60}:new[]{105,0,106,1,107,2,108,3,109})
                    if(!g.Play(move)) throw new Exception("Habit fixture");
                log.Finish(g,resigned,DateTime.Now,10,1,assisted);
            }
            Finish();
            if(b.habits.Games!=0) throw new Exception("Habits must be opt-in");
            b.habits.enabled=true;
            Finish(true);Finish(false,true);
            b.natural=false;
            Finish();
            b.natural=true;
            if(b.habits.Games!=0) throw new Exception("Excluded game recorded");
            for(int i=0;i<3;i++) Finish();
            int Pick(int seed,bool allow,out string decision)
            {
                var g=new LovePlusGomoku();
                g.Play(112);
                var move=g.Reply(new System.Random(seed),2,-1,b,allowHabits:allow);
                decision=g.LastDecision;
                if(!g.Play(move) || !g.UndoPair() || !g.LastDecision.Contains("撤回"))
                    throw new Exception("Stale diagnosis");
                return move;
            }
            if(Pick(7,true,out var waiting)!=Pick(7,false,out _) || !waiting.Contains("未参考"))
                throw new Exception("Warmup");
            Finish();
            if(log.recent.Count!=0 || log.scoresheets.Count!=0 ||
                !b.habits.Describe(1).Contains("16/16") || !b.habits.Describe(7).Contains("0/4"))
                throw new Exception("Wrong denominator or undo leak");
            int changed=0;
            for(int i=0;i<120;i++)
            {
                int original=Pick(i,false,out _), move=Pick(i,true,out var decision);
                if((original!=move)!=decision.Contains("改变了首选")) throw new Exception("Diagnosis drift");
                if(move!=original) changed++;
            }
            if(changed==0 || changed>=60) throw new Exception("Preference missing or too strong");
            var copy=b.Copy();
            for(int i=0;i<20;i++) Finish(vertical:true);
            if(b.habits.Games!=20 || !b.habits.Describe(1).Contains("0/80") ||
                !copy.habits.Describe(1).Contains("16/16")) throw new Exception("Window or copy");
            var run=new LovePlusGomokuTraining(copy,1,1,0,19);
            while(!run.Done) run.Step();
            if(copy.habits.Games!=4) throw new Exception("Training leaked into habits");
            copy.ResetLearning();
            if(copy.habits.Games!=0 || b.habits.Games!=20) throw new Exception("Habit reset scope");
        }

        public static void VerifyAttention()
        {
            var legacy=new LovePlusGomokuBrain {
                natural=true, weights=new[]{.1f,.2f,.3f,.4f},experience=new[]{3,4,5,6,7},
                lastGain=new[]{1,0,0,0,0},credit=new[]{.25f,0,0,0,0}
            };
            var copy=legacy.Copy();
            if(copy.weights.Length!=40 || copy.experience.Length!=11 || copy.weights[3]!=.4f ||
                copy.experience[4]!=7 || copy.credit[0]!=.25f || copy.lastGain[0]!=1 ||
                copy.experience[10]!=0 || copy.weights[39]!=0) throw new Exception("Legacy growth migration");
            copy.ResetLearning();
            if(copy.weights.Length!=40 || copy.experience.Length!=11 || legacy.experience[0]!=3)
                throw new Exception("Reset or copy isolation");

            int Blocks(int[] moves,int tier,int xp)
            {
                int count=0;
                var b=new LovePlusGomokuBrain {natural=true,tier=tier};
                for(int i=0;i<b.experience.Length;i++) b.experience[i]=xp;
                for(int i=0;i<100;i++)
                {
                    var g=new LovePlusGomoku();
                    foreach(var cell in moves) if(!g.Play(cell)) throw new Exception("Fixture");
                    if(g.Reply(new System.Random(31*i+13),2,-1,b)==109) count++;
                }
                return count;
            }
            var near=new[]{105,52,106,100,107,201,108};
            var attack=new[]{105,50,106,51,107,52,108};
            var far=new[]{105,52,106,100,107,201,108,5,188};
            int first=Blocks(near,1,0);
            if(first<35 || first>80 || Blocks(attack,1,0)>=first || Blocks(far,1,0)>=first ||
                Blocks(near,1,160)<=first || Blocks(near,4,0)!=100)
                throw new Exception("Attention, distraction or skill progression");
            var winning=new LovePlusGomoku();
            foreach(int move in new[]{105,0,106,1,107,2,108,3,188}) winning.Play(move);
            if(winning.Reply(new System.Random(7),2,0,new LovePlusGomokuBrain{natural=true,tier=4})!=4)
                throw new Exception("Take win before blocking");
            var run=new LovePlusGomokuTraining(copy,10,2,-1,73,1);
            while(!run.Done) run.Step();
            if(Array.FindIndex(copy.weights,4,v=>v!=0)<0 || copy.experience[7]==0 ||
                copy.experience[5]==0 || copy.experience[9]==0) throw new Exception("No new growth");
        }

        public static void VerifyHistory()
        {
            var log=new LovePlusGameJournal {recordMoves=true};
            var now=new DateTime(2026,12,15,13,0,0);
            LovePlusGomoku Win(int row)
            {
                var game=new LovePlusGomoku();
                foreach(int move in new[]{0,15,1,16,2,17,3,18,4})
                    if(!game.Play(move+row*15)) throw new Exception("Invalid replay fixture");
                return game;
            }
            var first=Win(0);
            var second=Win(2);
            log.Finish(first,false,now,30,0,false,now,false,"对局互动");
            log.Finish(second,false,now,30,0,false,now,false);
            var entries=log.History();
            if(entries.Count!=2 || entries[0].Moves!=second.Encode() || entries[1].Moves!=first.Encode() ||
                entries[1].Interaction!="对局互动") throw new Exception("Same minute pairing");
            if(!entries[1].Open(out var replay) || replay.Count!=9 || replay.Result!=1 ||
                replay.At(9).Encode()!=first.Encode() || replay.Highlight<1 || replay.Explain(9).Length==0)
                throw new Exception("Replay validation");
            var branch=replay.At(6);
            if(!branch.Play(100) || replay.At(6)[100]!=0 || replay.At(9).Encode()!=first.Encode())
                throw new Exception("Replay modified by practice");
            if(!log.RemoveEntry(entries[0]) || log.History().Count!=1 || log.scoresheets.Count!=1 ||
                log.wins!=2 || log.History()[0].Moves!=first.Encode()) throw new Exception("Delete scope");
            log.scoresheets.Clear();
            if(log.History()[0].Open(out _)) throw new Exception("Cleared sheet replayed");
            log.recent.Add("2026-12-15 13:00  五子棋 · 胜  9手  30秒  悔棋0次");
            log.scoresheets.Add("2026-12-15 13:00|胜|"+first.Encode());
            var legacy=log.History();
            if(legacy.Count!=3 || !legacy[2].Legacy || legacy[2].HasSummary || !legacy[2].Open(out _))
                throw new Exception("Legacy pairing");
            foreach(string bad in new[]{"bad","/w==","AAA=",first.Encode()+"AQ=="})
                if(LovePlusGomokuReplay.TryOpen(bad,out _)) throw new Exception("Malformed moves");
            log.memories=false;
            var resigned=new LovePlusGomoku();
            resigned.Play(5);resigned.Play(6);
            log.Finish(resigned,true,now.AddMinutes(2),8,0);
            if(!log.History()[0].Open(out var early) || early.Result!=0 || log.History()[0].HasSummary)
                throw new Exception("Sheet only");
            log.memories=true;
            for(int i=0;i<105;i++) log.Finish(Win(0),false,now.AddDays(1),10,0);
            if(log.recent.Count!=100 || log.History().Count!=log.scoresheets.Count)
                throw new Exception("Archived sheet lost");
        }

        public static void VerifySaveSeparation()
        {
            var temp=Path.Combine(Path.GetTempPath(),"nlpp-split-"+Guid.NewGuid().ToString("N"));
            var root=Path.Combine(temp,"saves");
            var store=new LovePlusJsonSaveStore(root);
            const string slot="save01";
            var main=Path.Combine(root,slot+".json");
            var backup=Path.Combine(root,slot+".bak");
            void Need(bool value,string stage)
            {
                if (!value) throw new InvalidOperationException("Save separation: "+stage);
            }
            void RoundTrip(string id,bool full,int wins)
            {
                string zip=Path.Combine(temp,id+".zip");
                LovePlusLocalBackup.Export(root,zip,full);
                var restored=Path.Combine(temp,id);
                LovePlusLocalBackup.Prepare(restored,zip);
                LovePlusLocalBackup.Confirm(restored);
                LovePlusLocalBackup.Activate(restored);
                foreach(var path in Directory.GetFiles(restored,"save01.*"))
                    Need(!File.ReadAllText(path).Contains("casual_games"),id+" inline data");
                Need(Directory.Exists(Path.Combine(restored,"extensions"))==full,id+" extension folder");
                var reloaded=new LovePlusPersistentSession(new LovePlusJsonSaveStore(restored),slot);
                Need(reloaded.TryLoad(),id+" reload");
                var journal=reloaded.Progression.GameJournal(0);
                Need(journal.wins==(full?wins:0) && journal.brain.trainingGames==(full?11:0) &&
                    journal.scoresheets.Count==(full?1:0) && journal.adaptation.Count==(full?1:0),id+" journal");
                Need(journal.brain.habits.Games==(full?1:0) && journal.brain.habits.enabled==full,id+" habits");
                if(full && !journal.History()[0].Open(out _)) throw new Exception("ZIP replay");
                Need(reloaded.Progression.GameJournal(1).losses==(full?2:0),id+" character binding");
            }
            try
            {
                var player=new LovePlusPersistentSession(store,slot);
                var games=player.Progression.GameJournal(0);
                games.wins=7;games.brain.trainingGames=11;
                games.brain.habits.enabled=true;
                var fixture=new LovePlusGomoku();
                foreach(int cell in new[]{105,0,106,1,107,2,108,3,109}) fixture.Play(cell);
                var learner=new LovePlusGameJournal { brain=games.brain, memories=false };
                games.brain.natural=true;
                learner.Finish(fixture,false,DateTime.Now,10,0);
                games.brain.natural=false;
                var g=new LovePlusGomoku();
                g.Play(0);g.Play(1);
                games.recordMoves=true;
                games.Finish(g,true,DateTime.Now,2,0,true,null,false,"提示");
                games.adaptation.mode=1;
                games.adaptation.Record(2,true,3,0,0,0);
                player.Progression.GameJournal(1).losses=2;
                var original=player.Save();
                Need(!File.ReadAllText(main).Contains("casual_games"),"clean JSON");
                Need(store.Load(slot).progression.casual_games[0].wins==7,"initial");
                var remapped = new LovePlusJsonSaveStore(Path.Combine(temp,"remapped"));
                foreach (bool full in new[]{true,false})
                {
                    string selected = Path.Combine(temp,"selected-"+full+".zip");
                    LovePlusLocalBackup.ExportSlots(root, selected, new[]{0}, full);
                    LovePlusLocalBackup.ImportSlot(selected,0,remapped,3,allowOverwrite:true);
                    var imported = new LovePlusPersistentSession(remapped,"save04");
                    Need(imported.TryLoad(),"remapped slot");
                    var result = imported.Progression.GameJournal(0);
                    Need(result.wins==(full?7:0) && result.brain.trainingGames==(full?11:0) &&
                        result.scoresheets.Count==(full?1:0),"remapped journal "+full);
                }
                var sameRevision=store.Load(slot);
                sameRevision.progression.casual_games[0].wins=9;
                store.Save(slot,sameRevision);
                Need(store.Load(slot).progression.casual_games[0].wins==9,"journal-only update");
                File.WriteAllText(main,"broken");
                Need(store.Load(slot).progression.casual_games[0].wins==7,"journal-only rollback");
                store.Delete(slot);
                Need(!Directory.Exists(Path.Combine(root,"extensions","minigames",slot)),"delete");
                // Simulate the previous APK, including export before resaving.
                File.WriteAllText(main,LovePlusSaveCodec.Serialize(original));
                RoundTrip("legacy-full",true,7);
                RoundTrip("legacy-standard",false,0);
                Need(File.ReadAllText(main).Contains("casual_games"),"read-only export");
                var migrated=new LovePlusPersistentSession(store,slot);
                Need(migrated.TryLoad(),"legacy load");
                migrated.Progression.GameJournal(0).wins++;
                migrated.Save();
                Need(!File.ReadAllText(main).Contains("casual_games") &&
                    !File.ReadAllText(backup).Contains("casual_games"),"migration");
                RoundTrip("full",true,8);
                RoundTrip("standard",false,0);
                var latest=File.ReadAllText(main);
                File.WriteAllText(main,"broken");
                Need(store.Load(slot).progression.casual_games[0].wins==7,"backup pairing");
                File.WriteAllText(main,latest);
                Need(store.TryImportEmptySlot("save02",store.Load(slot)),"empty slot import");
                store.Delete(slot);
                Need(store.Load("save02").progression.casual_games[0].wins==8,"slot isolation");
                File.WriteAllText(main,latest);
                Need(store.Load(slot).progression.casual_games==null,"reused slot");
            }
            finally { if(Directory.Exists(temp)) Directory.Delete(temp,true); }
        }

        private static void VerifyTiming()
        {
            void Check(int[] history, int reply, float low, float high)
            {
                var game = new LovePlusGomoku();
                foreach (int cell in history)
                    if (!game.Play(cell)) throw new Exception("Invalid timing fixture");
                string before = game.Encode();
                if (!Mathf.Approximately(game.ReplySeconds(reply, 0), low) ||
                    !Mathf.Approximately(game.ReplySeconds(reply, 1), high) ||
                    game.Encode() != before)
                    throw new Exception("Unexpected reply timing or board mutation");
            }
            Check(new[] {112}, 113, .6f, 1.2f);
            Check(new[] {0, 32, 10, 69, 91, 170, 98}, 111, 1f, 2f);
            Check(new[] {110, 0, 111, 17, 112, 49, 113}, 114, 2f, 4f);
            Check(new[] {0, 110, 17, 111, 49, 112, 71, 113, 154}, 114, .4f, .8f);
        }

        private static void Verify(string dir)
        {
            VerifyReview();
            VerifyTeaching();
            VerifyRegret();
            VerifyHabits();
            VerifyAttention();
            VerifyHistory();
            VerifySaveSeparation();
            VerifyPractice();
            VerifyTiming();
            const int w = 1080, h = 2460;
            var root = new GameObject("Portrait",typeof(RectTransform),typeof(Canvas));
            var bounds = (RectTransform)root.transform;
            bounds.sizeDelta = new Vector2(240, h / 4.5f);
            root.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var camera = new GameObject("Capture",typeof(Camera)).GetComponent<Camera>();
            var old = RenderTexture.active;
            var target = new RenderTexture(w,h,24);
            try
            {
                camera.transform.position = new Vector3(0,0,-10);
                camera.orthographic = true;
                camera.orthographicSize = h / 9f;
                camera.backgroundColor = new Color32(102,156,179,255);
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.targetTexture = target;
                camera.cullingMask = 1 << 30;
                var font = LovePlusFonts.Current(LovePlusFontRole.Interface);
                var safe = (RectTransform)new GameObject("Safe", typeof(RectTransform)).transform;
                safe.SetParent(bounds,false);
                safe.gameObject.AddComponent<LovePlusSafeArea>();
                var host = new GameObject("Room test");
                host.SetActive(false);
                host.transform.SetParent(root.transform, false);
                var demo = host.AddComponent<LovePlusDemoBootstrap>();
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var type = typeof(LovePlusDemoBootstrap);
                type.GetField("canvas",flags).SetValue(demo,root.GetComponent<Canvas>());
                type.GetField("safeAreaRoot",flags).SetValue(demo,safe);
                type.GetField("uiFont",flags).SetValue(demo,font);
                type.GetMethod("EnsureRoomEnvironmentCreated",flags).Invoke(demo,null);
                safe.anchorMin=Vector2.zero; safe.anchorMax=new Vector2(1,2338f/h);
                safe.offsetMin=safe.offsetMax=Vector2.zero;
                var folder=Path.Combine(dir,Guid.NewGuid().ToString("N"));
                var saves=Path.Combine(folder,"saves");
                Directory.CreateDirectory(saves);
                var store=new LovePlusJsonSaveStore(saves);
                var profile=new LovePlusPlayerProfile("相川","太郎","あいかわ","たろう",5,19);
                var doc=LovePlusStoryModeSession.PrepareQuickStart(profile,0,DateTime.Now,LovePlusStoryModeDemoContent.Create(),folder);
                doc.progression.casual_games=null;
                store.TryImportEmptySlot("save01",doc);
                var session=new LovePlusPersistentSession(store,"save01");
                if(!session.TryLoad()) throw new Exception("fixture");
                type.GetField("persistentSession",flags).SetValue(demo,session);
                type.GetMethod("ShowLoverMinigames",flags).Invoke(demo,null);
                void Click(string name)
                {
                    foreach(var button in safe.GetComponentsInChildren<Button>())
                        if(button.name==name && button.interactable) {button.onClick.Invoke();return;}
                    throw new Exception("Missing "+name);
                }
                void CheckHelp(string key,string expected)
                {
                    Click("说明 "+key);
                    var dialog=safe.GetComponentInChildren<LovePlusInformationDialog>();
                    if(!dialog || !dialog.TitleLabel.text.StartsWith(key+" · ") || !dialog.MessageLabel.text.Contains(expected))
                        throw new Exception("Missing explanation for "+key);
                    Shot("help-"+key);
                    Object.DestroyImmediate(dialog.transform.parent.gameObject);
                }
                void Shot(string name)
                {
                    foreach(var tr in root.GetComponentsInChildren<Transform>(true)) tr.gameObject.layer=30;
                    Canvas.ForceUpdateCanvases();
                    camera.Render();
                    RenderTexture.active=target;
                    var shot=new Texture2D(w,h,TextureFormat.RGB24,false);
                    shot.ReadPixels(new Rect(0,0,w,h),0,0); shot.Apply();
                    File.WriteAllBytes(Path.Combine(dir,name+".png"),shot.EncodeToPNG());
                    Object.DestroyImmediate(shot);
                }
                Shot("menu");
                Click("More Games");
                Shot("home");
                Click("共同回忆"); Click("返回");
                LovePlusHomeSdPresenter Avatar()
                {
                    var found=Array.FindAll(safe.GetComponentsInChildren<LovePlusHomeSdPresenter>(true),
                        x=>x.name=="Partner");
                    if(found.Length!=1 || !found[0].isActiveAndEnabled) throw new Exception("Expected one active partner");
                    return found[0];
                }
                var boardHidden=typeof(LovePlusHomeSdPresenter).GetField("boardHidden",flags);
                void CheckAvatar(LovePlusHomeSdPresenter expected,bool hidden,string page)
                {
                    var avatar=Avatar();
                    if(avatar!=expected) throw new Exception(page+" recreated partner");
                    if((bool)boardHidden.GetValue(avatar)!=hidden)
                        throw new Exception(page+" did not set partner hidden state to "+hidden);
                    if(hidden) return;

                    var avatarBase=avatar.transform.parent.Find("头像底");
                    if(!avatarBase || avatar.transform.GetSiblingIndex()<=avatarBase.GetSiblingIndex())
                        throw new Exception(page+" did not layer the partner above the avatar background");
                }
                Click("五子棋"); Shot("lobby");
                var lobbyAvatar=Avatar();
                CheckAvatar(lobbyAvatar,false,"Lobby");
                Click("共同战绩");
                CheckAvatar(lobbyAvatar,true,"History");
                Click("返回");
                CheckAvatar(lobbyAvatar,false,"Return from history");
                Click("棋力与教练");
                CheckAvatar(lobbyAvatar,true,"Brain and coach settings");
                CheckHelp("棋力模式","切回经典模式");
                Click("棋力模式    经典模式");
                Click("起始水平    初学者");
                Click("起始水平    入门"); Click("起始水平    普通");
                Click("起始水平    熟练"); Click("起始水平    零基础");
                Click("玩家习惯"); Click("记录玩家习惯    关闭"); Shot("habits"); Click("返回");
                Click("教练设置"); Click("对局教练    关闭"); Shot("coach");
                Click("返回"); Shot("brain"); Click("保存并返回");
                CheckAvatar(lobbyAvatar,false,"Return from brain and coach settings");
                Click("陪她练棋");
                CheckAvatar(lobbyAvatar,true,"Practice");
                CheckHelp("训练局数","下一盘");
                CheckHelp("训练经验倍率","四分之一点");
                Click("返回");
                CheckAvatar(lobbyAvatar,false,"Return from practice");
                Click("返回更多游戏");
                if(lobbyAvatar) throw new Exception("Partner survived leaving Gomoku");
                Click("通用设置"); Shot("settings");
                Click("角色显示    二头身小人"); Click("保存并返回");
                Click("五子棋");
                if(Array.Exists(safe.GetComponentsInChildren<LovePlusHomeSdPresenter>(true),x=>x.name=="Partner"))
                    throw new Exception("Static portrait loaded a model");
                Click("返回更多游戏"); Click("通用设置");
                Click("角色显示    静态头像"); Click("角色显示    关闭"); Click("保存并返回");
                Click("五子棋");
                var gameAvatar=Avatar();
                Click("对局设置");
                CheckAvatar(gameAvatar,true,"Game settings");
                Click("落子诊断    关闭"); Click("游玩记录设置"); Shot("records");
                Click("五子棋 · 保存棋谱    关闭"); Click("保存并返回");
                Click("保存并返回");
                CheckAvatar(gameAvatar,false,"Return from game settings");
                Click("开始对局");
                if(Avatar()!=gameAvatar) throw new Exception("Invitation recreated partner");
                Click("确认邀请");
                if(Avatar()!=gameAvatar) throw new Exception("Board recreated partner");
                var board=safe.GetComponentInChildren<LovePlusGomokuBoard>();
                var select=(Action<int>)typeof(LovePlusGomokuBoard).GetField("Selected",flags).GetValue(board);
                Click("聊天"); Click("给我个提示吧"); Shot("hint");
                Click("落子"); Click("悔棋"); select(112); select(112);
                Shot("board");
                Click("聊天"); Click("开发者诊断"); Shot("decision");
                var diagnosis=safe.GetComponentInChildren<LovePlusInformationDialog>();
                if(!diagnosis.MessageLabel.text.Contains("第 2 手")) throw new Exception("Last decision missing");
                diagnosis.CancelButton.onClick.Invoke();
                Shot("decision-map");
                Click("返回诊断");
                diagnosis.ConfirmButton.onClick.Invoke();
                Click("退出"); Click("落子");
                Shot("result");
                Click("赛后复盘"); Shot("review");
                safe.GetComponentInChildren<LovePlusInformationDialog>().ConfirmButton.onClick.Invoke();
                var zip=Path.Combine(folder,"export.zip");
                LovePlusLocalBackup.Export(saves,zip,true);
                var destination=Path.Combine(folder,"restore");
                Directory.CreateDirectory(destination);
                LovePlusLocalBackup.Prepare(destination,zip);
                LovePlusLocalBackup.Confirm(destination);
                LovePlusLocalBackup.Activate(destination);
                var restored=new LovePlusPersistentSession(new LovePlusJsonSaveStore(destination),"save01");
                if(!restored.TryLoad()) throw new Exception("restore");
                var log=restored.Progression.GameJournal(0);
                if(log.brain.tier!=1 || log.brain.experience[4]!=0 || !log.brain.natural || !log.brain.coach || log.brain.games!=0 || log.losses!=1 || log.recent.Count!=1 || !log.recent[0].Contains("辅助") || log.scoresheets.Count!=1 ||
                    restored.Progression.GameJournal(1).losses!=0) throw new Exception("journal");
                Click("落子"); // The result screen relabels this button 再来一局.
                if(Avatar()!=gameAvatar) throw new Exception("Rematch recreated partner");
                var fresh=safe.GetComponentInChildren<LovePlusGomokuBoard>();
                if(!fresh || fresh==board || session.Progression.GameJournal(0).recent.Count!=1)
                    throw new Exception("Rematch should open a new board without settling twice");
                Click("退出");
                Click("对局设置"); Click("游玩记录设置"); Click("清除详细记录"); Click("确认清除"); Click("保存并返回");
                Click("保存并返回"); Click("返回更多游戏");
                Click("共同回忆"); Shot("memories"); Click("返回");
                Click("返回小游戏"); Click("More Games");
                var clean=new LovePlusPersistentSession(store,"save01");
                if(!clean.TryLoad() || clean.Progression.GameJournal(0).scoresheets.Count!=0 ||
                    clean.Progression.GameJournal(0).losses!=1) throw new Exception("clear");
                var progress=session.Progression;
                var points=progress.PlayerActive;
                points.Add(4);
                int initial=points.Current;
                var affection=progress.LoverMode.Friendship;
                Click("通用设置");
                Click("结算消耗 1 行动点    关闭");
                Click("影响恋爱关系    关闭");
                Click("保存并返回");
                Click("五子棋");
                for (int round=0; round<2; round++)
                {
                    Click("开始对局"); Click("确认邀请");
                    var live=safe.GetComponentInChildren<LovePlusGomokuBoard>();
                    var tap=(Action<int>)typeof(LovePlusGomokuBoard).GetField("Selected",flags).GetValue(live);
                    for(int i=0;i<225;i++) { tap(i); tap(i); }
                    Click("赛后复盘");
                    var summary=safe.GetComponentInChildren<LovePlusInformationDialog>();
                    if(summary.CancelButton.gameObject.activeInHierarchy)
                    {
                        Shot("finish-review");
                        summary.CancelButton.onClick.Invoke();
                        Shot("key-board");
                        if(round==0)
                        {
                            Click("教她这一手");
                            Shot("teach");
                            Click("前一手"); Click("后一手");
                            var guide=Array.Find(safe.GetComponentsInChildren<LovePlusGomokuBoard>(),v=>v.name=="指导棋盘");
                            if(!guide) throw new Exception("Missing teaching board");
                            var choose=(Action<int>)typeof(LovePlusGomokuBoard).GetField("Selected",flags).GetValue(guide);
                            for(int cell=0;cell<225;cell++) choose(cell);
                            Click("教她下这"); Shot("teach-response");
                            Click("结束指导");
                        }
                        else Click("关闭关键手");
                    }
                    else summary.ConfirmButton.onClick.Invoke();
                    if(points.Current!=initial-round-1 || !affection.HasValue ||
                        progress.LoverMode.Friendship!=affection+1 ||
                        progress.GameJournal(0).recent.Count!=round+2)
                        throw new Exception("Natural settlement or daily cap");
                    Click("退出");
                }
                var saved=new LovePlusPersistentSession(store,"save01");
                if (!saved.TryLoad() || saved.Progression.LoverMode.Friendship!=affection+1 ||
                    saved.Progression.PlayerActive.Current!=initial-2) throw new Exception("Linked values not persisted");
                var brain=saved.Progression.GameJournal(0).brain;
                if(brain.experience[4]<=0 || brain.games!=2 || Array.TrueForAll(brain.weights,v=>v==0) ||
                    saved.Progression.GameJournal(1).brain.games!=0) throw new Exception("Training persistence");
                Click("她的棋风"); Shot("form"); Click("返回");
                Click("棋力与教练"); Click("成长记录"); Shot("growth");
                root.GetComponent<Canvas>().worldCamera=camera;
                var raycaster=root.AddComponent<GraphicRaycaster>();
                var eventSystem=root.AddComponent<EventSystem>();
                void TapPage(string buttonName,string expected)
                {
                    Canvas.ForceUpdateCanvases();
                    camera.Render();
                    var button=Array.Find(safe.GetComponentsInChildren<Button>(),b=>b.name==buttonName);
                    var pointer=new PointerEventData(eventSystem){position=camera.WorldToScreenPoint(button.transform.position)};
                    var hits=new System.Collections.Generic.List<RaycastResult>();
                    raycaster.Raycast(pointer,hits);
                    if(hits.Count==0 || hits[0].gameObject.GetComponentInParent<Button>()!=button)
                        throw new Exception("Blocked pager "+buttonName+" "+(hits.Count==0?"no hit":hits[0].gameObject.name));
                    ExecuteEvents.Execute(button.gameObject,pointer,ExecuteEvents.pointerDownHandler);
                    ExecuteEvents.Execute(button.gameObject,pointer,ExecuteEvents.pointerUpHandler);
                    ExecuteEvents.Execute(button.gameObject,pointer,ExecuteEvents.pointerClickHandler);
                    if(!Array.Exists(safe.GetComponentsInChildren<Text>(),t=>t.text==expected))
                        throw new Exception("Missing page "+expected);
                }
                TapPage("下一页","2 / 3"); TapPage("下一页","3 / 3"); Shot("growth3");
                Click("成长详情"); TapPage("上一页","2 / 3"); Shot("growth-details");
                TapPage("上一页","1 / 3"); TapPage("下一页","2 / 3"); TapPage("下一页","3 / 3"); Click("返回");
                Click("重置成长数据"); Click("取消"); Click("返回");
                Click("起始水平    初学者"); Click("棋力模式    成长模式"); Click("保存并返回");
                var paused=new LovePlusPersistentSession(store,"save01");
                if(!paused.TryLoad() || paused.Progression.GameJournal(0).brain.natural ||
                    paused.Progression.GameJournal(0).brain.tier!=2 || paused.Progression.GameJournal(0).brain.games!=2) throw new Exception("Switch erased learning");
                Click("棋力与教练"); Click("成长记录"); Click("重置成长数据"); Click("确认重置");
                if(session.Progression.GameJournal(0).brain.experience[4]!=0 || session.Progression.GameJournal(0).brain.tier!=2 || session.Progression.GameJournal(0).brain.games!=0 ||
                    session.Progression.GameJournal(0).recent.Count!=3) throw new Exception("Reset scope");
                // Use the same Skip save bridge as the live menu, then reload
                // the RT save and publish the isolated session exactly once.
                var baseline=session.Save();
                var clock=DateTime.Now;
                var skip=new LovePlusSkipSession(baseline,clock,
                    new LovePlusLoverScheduleEventResolver(LovePlusLoverSleepEventResolver.LoadFromResources()),()=>clock);
                session.BeginEvent("lover-skip");
                type.GetField("skipSession",flags).SetValue(demo,skip);
                type.GetField("skipBaseline",flags).SetValue(demo,baseline);
                type.GetField("skipReturnSession",flags).SetValue(demo,session);
                var view=session.CreateSkipHomeView(skip,()=>(LovePlusSaveDocument)
                    type.GetMethod("SaveSkipHomeBoundary",flags).Invoke(demo,null));
                type.GetField("persistentSession",flags).SetValue(demo,view);
                int ap=view.Progression.PlayerActive.Current;
                var slot=skip.Plan.CurrentSlot;
                var friendship=view.Progression.LoverMode.Friendship;
                type.GetMethod("OpenCasualRoom",flags).Invoke(demo,null);
                Click("五子棋"); Click("开始对局"); Click("确认邀请");
                var skipBoard=safe.GetComponentInChildren<LovePlusGomokuBoard>();
                var play=(Action<int>)typeof(LovePlusGomokuBoard).GetField("Selected",flags).GetValue(skipBoard);
                for(int i=0;i<225;i++){play(i);play(i);}
                var reloaded=new LovePlusPersistentSession(store,"save01");
                if(!reloaded.TryLoad() || reloaded.Progression.GameJournal(0).recent.Count!=4 ||
                    !reloaded.Progression.GameJournal(0).recent[0].Contains("SKIP") ||
                    view.Progression.PlayerActive.Current!=ap || skip.Plan.CurrentSlot!=slot ||
                    view.Progression.LoverMode.Friendship!=friendship) throw new Exception("Skip settlement");
                skip.ReturnToRealTime();
                session.PublishCompletedSkip(skip,(LovePlusSaveDocument)type.GetField("skipBaseline",flags).GetValue(demo));
                if(session.Progression.GameJournal(0).recent.Count!=4) throw new Exception("Skip journal handoff");
                type.GetField("skipSession",flags).SetValue(demo,null);
                type.GetField("persistentSession",flags).SetValue(demo,reloaded);
                type.GetMethod("OpenCasualRoom",flags).Invoke(demo,null);
                var journal=reloaded.Progression.GameJournal(0);
                int learned=journal.brain.games, sheets=journal.scoresheets.Count;
                if(sheets==0) throw new Exception("Expected saved sheets");
                Click("五子棋"); Click("对局设置"); Click("游玩记录设置"); Shot("record-settings");
                Click("清空共同战绩"); Shot("clear-records"); Click("取消");
                if(journal.recent.Count!=4) throw new Exception("Cancel clear");
                Click("清空共同战绩"); Click("确认清空");
                var cleared=new LovePlusPersistentSession(store,"save01");
                if(!cleared.TryLoad()) throw new Exception("Reload cleared journal");
                var after=cleared.Progression.GameJournal(0);
                if(after.wins+after.losses+after.draws!=0 || after.recent.Count!=0 ||
                    after.scoresheets.Count!=sheets || after.brain.games!=learned) throw new Exception("Clear scope");
                journal.wins=1;
                Click("保存并返回"); Click("游玩记录设置"); Click("清空共同战绩");
                Click("同时删除棋谱    关闭"); Click("确认清空");
                if(journal.scoresheets.Count!=0 || journal.wins!=0) throw new Exception("Clear sheets");
                Directory.Delete(folder,true);
            }
            finally
            {
                RenderTexture.active=old;
                camera.targetTexture=null;
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(camera.gameObject);
                Object.DestroyImmediate(root);
            }
        }
    }
}
