using System;
using System.Globalization;
using System.Speech.Synthesis;
using System.Text;
using System.Security;

// One utterance per process. No shell, network, files or user text in process arguments.
static class LocalVoice
{
    static int Main(string[] args)
    {
        try
        {
            Console.InputEncoding = new UTF8Encoding(false,true);
            using (var voice = new SpeechSynthesizer())
            {
                if (args.Length == 1 && args[0] == "--voices")
                {
                    foreach (var entry in voice.GetInstalledVoices())
                        if (entry.Enabled) Console.WriteLine(entry.VoiceInfo.Culture.Name + "\t" + entry.VoiceInfo.Name);
                    return 0;
                }
                bool probe = args.Length == 1 && args[0] == "--probe";
                if (!probe && args.Length != 0) return 2;
                var buffer = new System.IO.MemoryStream();
                if (probe) voice.SetOutputToWaveStream(buffer);
                string selected = Console.ReadLine();
                string locale = Console.ReadLine();
                int rate = int.Parse(Console.ReadLine(), CultureInfo.InvariantCulture);
                int pitch = int.Parse(Console.ReadLine(), CultureInfo.InvariantCulture);
                int volume = int.Parse(Console.ReadLine(), CultureInfo.InvariantCulture);
                string text = Console.In.ReadToEnd();
                if (text.Length == 0 || text.Length > 8192 || pitch < -40 || pitch > 40 || volume < 0 || volume > 100 || rate < -10 || rate > 10) return 2;
                if (selected.Length != 0) voice.SelectVoice(selected);
                if (locale.Length != 0)
                {
                    var culture = CultureInfo.GetCultureInfo(locale);
                    if (selected.Length == 0)
                        voice.SelectVoiceByHints(VoiceGender.NotSet, VoiceAge.NotSet, 0, culture);
                    if (voice.Voice.Culture.TwoLetterISOLanguageName != culture.TwoLetterISOLanguageName) return 3;
                }
                voice.Volume = volume;
                voice.Rate = rate;
                string markup = "<speak version=\"1.0\" xmlns=\"http://www.w3.org/2001/10/synthesis\" xml:lang=\"" +
                    voice.Voice.Culture.Name + "\"><prosody pitch=\"" + (pitch >= 0 ? "+" : "") +
                    pitch.ToString(CultureInfo.InvariantCulture) + "%\">" + SecurityElement.Escape(text) + "</prosody></speak>";
                voice.SpeakSsml(markup);
                if (probe)
                {
                    voice.SetOutputToNull();
                    Console.WriteLine(buffer.Length);
                    if (buffer.Length <= 44) return 4;
                }
            }
            return 0;
        }
        catch (Exception) { return 1; }
    }
}
