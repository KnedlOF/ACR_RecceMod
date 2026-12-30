// ACR Recce - microphone, voice, keys and wheel buttons.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Speech.Recognition;
using System.Speech.Recognition.SrgsGrammar;
using System.Speech.Synthesis;
using System.Windows.Forms;

namespace AcrRecce
{
    /// <summary>Listens for pacenote words only. Windows' own recogniser: works offline, nothing leaves the PC.</summary>
    public class Listener : IDisposable
    {
        SpeechRecognitionEngine _r; Grammar _yes; bool _asking;
        /// <summary>On while the page asks "delete this one?": only then are yes, no and the line numbers listened for.</summary>
        public bool Asking { get { return _asking; } set { if (_asking == value) return; _asking = value; if (_yes != null) try { _yes.Enabled = value; } catch (InvalidOperationException) { } } }
        public string Problem = "";
        public event Action<string, double, double> Heard = delegate { }; // text, confidence, how many seconds it took to say

        // Calls are built like calls: "caution" / corner / details / distance, up to three corners in a breath. Letting any word follow
        // any other made the recogniser miss most of them. US English is far better here than UK English, whatever the accent.
        const string Before = "caution,careful,watch out,crest,over crest,big crest,small crest,jump,big jump,small jump,over jump,over bridge,bridge,dip,bump,bumps,brake,heavy brake,slow down,junction,gravel,on gravel,on asphalt," +
            "water splash,finish,narrows,and,into,ruts,rough,tunnel,gate,flat out,long straight,downhill,uphill,ford,blind,hidden,long,very long,short,tightening,opening,don't cut";
        const string After = "long,very long,short,tightens,tightening,tightens late,tightens to one,tightens to two,tightens to three,tightens to four,opens,opening,opens late,cut,don't cut,no cut,small cut,big cut,late,early,keep in,keep out," +
            "keep left,keep right,stay left,stay right,bad camber,plus,minus,narrows,widens,slippery,bumpy,over crest,over jump,rocks inside,ditch inside,logs inside";

        // Seldom said, so in a list of their own, weighed 0.3: 450 corner calls by robot voices were heard exactly as without them. At 0.45 and up "hairpin left" began to be lost; "loose" was heard for "remove".
        const string RareBefore = "rocks,logs,tree,ice,snow,mud,wet,handbrake,on ice,on snow,holes,crossroad,roundabout,big dip,jump maybe,through tunnel,water,keep middle";
        const string RareAfter = "rocks,rocks outside,tree,tree inside,tree outside,logs,logs outside,ditch,ditch outside,handbrake,caution inside,caution outside,wet,ice,mud,snow,keep middle,jump maybe,big dip,holes";

        static SrgsRule Rule(SrgsDocument d, string id, IEnumerable<string> words)
        { var r = new SrgsRule(id); r.Add(new SrgsOneOf(words.Select(w => new SrgsItem(w)).ToArray())); d.Rules.Add(r); return r; }
        static SrgsItem Some(int from, int to, SrgsRule r) { var i = new SrgsItem(from, to); i.Add(new SrgsRuleRef(r)); return i; }

        static SrgsDocument Doc(RecognizerInfo info, bool common, bool rare = false)
        {
            var d = new SrgsDocument { Culture = info.Culture };
            var before = Rule(d, "before", (common ? "caution,over crest,crest,jump,brake,narrows,and,into,flat out,long,tightens,opens,don't cut" : rare ? RareBefore : Before).Split(',')); var after = Rule(d, "after", (common ? "long,short,tightens,tightens to one,tightens to two,tightens to three,opens,opening,late,don't cut,cut,over crest,narrows" : rare ? RareAfter + "," + After : After).Split(','));
            string how = "one,two,three,four,five,six,hairpin,square,flat,kink,chicane" + (rare ? ",acute hairpin,open hairpin" : ""); // "left three" and "three left" are the same call
            var turn = Rule(d, "turn", new[] { "left", "right" }.SelectMany(s => how.Split(',').SelectMany(g => new[] { s + " " + g, g + " " + s })));
            var fix = Rule(d, "fix", Words.FixWords.Split(',').Where(w => !"correct,correct it,correct that,change it,make it a,no,sorry,actually,correct to,change to".Split(',').Contains(w)) /* "no" alone sounds too much like "left" */); var drop = Rule(d, "drop", Words.DropWords.Split(',').Concat(Words.BackWords.Split(',')).Concat(Words.TripWords.Split(',')).Concat(Words.SeveralWords).Concat(new[] { "faster", "tighter" }));
            var gone = new SrgsItem(); gone.Add(new SrgsOneOf("delete", "remove")); gone.Add(new SrgsRuleRef(turn)); // "delete right four"
            var only = Rule(d, "only", "one,two,three,four,five,six,left,right,faster,tighter".Split(','));
            var far = Rule(d, "far", Words.Phrases.Where(p => Words.IsDistance(p.Value)).Select(p => p.Key));
            var corner = new SrgsRule("corner"); corner.Add(Some(0, 1, before)); corner.Add(new SrgsRuleRef(turn)); corner.Add(Some(0, 2, after)); corner.Add(Some(0, 1, far)); d.Rules.Add(corner);
            var alone = new SrgsRule("alone"); alone.Add(new SrgsOneOf(new SrgsItem(new SrgsRuleRef(before)), new SrgsItem(new SrgsRuleRef(after)))); alone.Add(Some(0, 1, far)); d.Rules.Add(alone);
            // "correct it to left three", "make it four long", "change it to right", "make it don't cut"
            var grade = new SrgsItem(); grade.Add(new SrgsRuleRef(only)); grade.Add(Some(0, 2, after));
            var better = new SrgsRule("better"); better.Add(new SrgsRuleRef(fix)); better.Add(new SrgsOneOf(Some(1, 2, corner), grade, Some(1, 2, after))); d.Rules.Add(better);
            var call = new SrgsRule("call") { Scope = SrgsRuleScope.Public }; call.Add(new SrgsOneOf(Some(1, 3, corner), new SrgsItem(new SrgsRuleRef(alone)), new SrgsItem(new SrgsRuleRef(far)), new SrgsItem(new SrgsRuleRef(better)), new SrgsItem(new SrgsRuleRef(drop)), gone)); d.Rules.Add(call); d.Root = call; return d;
        }
        public static SpeechRecognitionEngine Make(bool learn)
        {
            var info = SpeechRecognitionEngine.InstalledRecognizers().Where(r => r.Culture.TwoLetterISOLanguageName == "en").OrderBy(r => r.Culture.Name == "en-US" ? 0 : 1).First();
            var e = new SpeechRecognitionEngine(info); e.LoadGrammar(new Grammar(Doc(info, true))); e.LoadGrammar(new Grammar(Doc(info, false)) { Weight = 0.3f }); e.LoadGrammar(new Grammar(Doc(info, false, true)) { Weight = 0.3f });
            if (!learn) { e.UpdateRecognizerSetting("AdaptationOn", 0); e.UpdateRecognizerSetting("PersistedBackgroundAdaptation", 0); }
            e.EndSilenceTimeout = TimeSpan.FromMilliseconds(350); e.EndSilenceTimeoutAmbiguous = TimeSpan.FromMilliseconds(500); return e;
        }

        /// <summary>Windows turns down many calls it heard right. One with a corner in it is good enough while Talk is held.</summary>
        /// <summary>"left four long" can sound like "delete four left". A call matters more than deleting, so "delete" has to be heard clearly.</summary>
        public static string Best(RecognitionResult r)
        {
            if (r == null) return ""; Func<string, bool> del = t => t.StartsWith("delete ") || t.StartsWith("remove "); if (!del(r.Text) || !Words.Parse(r.Text.Substring(7)).Any(Words.IsTurn)) return r.Text;
            if (r.Words[0].Confidence >= 0.5) return r.Text; var o = r.Alternates.FirstOrDefault(a => !del(a.Text)); return o == null ? "" : o.Text;
        }
        public static bool Usable(string text) { return Words.Orders(text ?? "").Any(o => o.Zero || o.Metres || o.Fix || o.Tokens.Any(Words.IsTurn)); }

        public void Start()
        {
            if (_r != null) return;
            try
            {
                _r = Make(true); _yes = new Grammar(new GrammarBuilder(new Choices(Words.AnswerWords.Split(','))) { Culture = _r.RecognizerInfo.Culture }) { Enabled = _asking }; _r.LoadGrammar(_yes); _r.SetInputToDefaultAudioDevice();
                _r.SpeechRecognized += (o, a) => Heard(Best(a.Result), a.Result.Confidence, a.Result.Audio == null ? 1 : a.Result.Audio.Duration.TotalSeconds);
                _r.SpeechRecognitionRejected += (o, a) => { var t = Best(a.Result); Heard(Usable(t) || (_asking && Words.Answer(t) != "" && a.Result.Confidence > 0.2) ? t : "", 0, 1); };
                _r.RecognizeAsync(RecognizeMode.Multiple); Problem = "";
            }
            catch (InvalidOperationException ex) { Problem = ex.Message.Contains("Sequence") ? "Windows has no English speech recogniser" : "No microphone found"; Stop(); }
            catch (Exception ex) { Problem = "Microphone: " + ex.Message; Stop(); }
        }
        public void Stop() { if (_r == null) return; var r = _r; _r = null; _yes = null; try { r.RecognizeAsyncCancel(); r.Dispose(); } catch (Exception) { } }
        public void Dispose() { Stop(); }
    }

    /// <summary>Keys and wheel / button box buttons, seen even while the game has the focus.</summary>
    public class Buttons
    {
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int k);
        [StructLayout(LayoutKind.Sequential)]
        struct JOYINFOEX { public int size, flags, x, y, z, r, u, v; public uint buttons; public int number, pov, r1, r2; }
        [DllImport("winmm.dll")] static extern int joyGetPosEx(int id, ref JOYINFOEX j);

        readonly Dictionary<int, uint> _joy = new Dictionary<int, uint>(); int _tick;
        HashSet<string> _down = new HashSet<string>();
        public HashSet<string> Pressed = new HashSet<string>(); // went down since the last poll

        public void Poll(bool allKeys, IEnumerable<string> wanted)
        {
            var now = new HashSet<string>();
            for (int id = 0; id < 16; id++)
            {
                // asking for a device that isn't there is slow: look for new ones only now and then
                if (!_joy.ContainsKey(id) && (_tick + id * 7) % 200 != 0) continue;
                var j = new JOYINFOEX { size = Marshal.SizeOf(typeof(JOYINFOEX)), flags = 0x80 };
                if (joyGetPosEx(id, ref j) != 0) { _joy.Remove(id); continue; }
                _joy[id] = j.buttons;
                for (int b = 0; b < 32; b++) if ((j.buttons & (1u << b)) != 0) now.Add("Wheel " + (id + 1) + " button " + (b + 1));
            }
            _tick++;
            if (allKeys) { for (int k = 8; k < 255; k++) if ((GetAsyncKeyState(k) & 0x8000) != 0 && k != 16 && k != 17 && k != 18) now.Add("Key " + (Keys)k); }
            else foreach (var w in wanted) { Keys k; if (w != null && w.StartsWith("Key ") && Enum.TryParse(w.Substring(4), out k) && (GetAsyncKeyState((int)k) & 0x8000) != 0) now.Add(w); }
            Pressed = new HashSet<string>(now.Where(n => !_down.Contains(n))); _down = now;
        }
        public bool IsDown(string name) { return name != null && _down.Contains(name); }
    }
}
