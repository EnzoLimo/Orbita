// Shared by the .NET Framework installer and the application.
namespace Orbita
{
    internal sealed class VoiceChoice
    {
        internal readonly string Id,Name,Language,LanguageName,Sample;
        private VoiceChoice(string id,string name,string language,string sample)
        {
            Id=id;Name=name;Language=id.Substring(0,2);LanguageName=language;Sample=sample;
        }
        public override string ToString(){return Name;}
        internal const string SelectionFile="initial-choice.txt";
        private const string Spanish="Hola, soy Órbita. ¿Qué te gustaría hacer hoy?";
        internal static readonly VoiceChoice[] All={
            new VoiceChoice("es_AR-daniela-high","Daniela · Argentina","Español",Spanish),
            new VoiceChoice("es_MX-claude-high","Claude · México","Español",Spanish),
            new VoiceChoice("es_ES-sharvard-medium","Sharvard F · España","Español",Spanish),
            new VoiceChoice("es_ES-davefx-medium","Dave · España","Español",Spanish),
            new VoiceChoice("en_US-ljspeech-medium","LJ · United States","English","Hi, I'm Orbita. What would you like to do today?"),
            new VoiceChoice("pt_BR-faber-medium","Faber · Brasil","Português","Olá, sou a Órbita. O que você gostaria de fazer hoje?"),
            new VoiceChoice("fr_FR-siwis-medium","Siwis · Suisse","Français","Bonjour, je suis Orbita. Que voulez-vous faire aujourd'hui ?"),
            new VoiceChoice("it_IT-paola-medium","Paola · Italia","Italiano","Ciao, sono Orbita. Che cosa vorresti fare oggi?"),
            new VoiceChoice("de_DE-thorsten-medium","Thorsten · Deutschland","Deutsch","Hallo, ich bin Orbita. Was möchtest du heute machen?")
        };
        internal static VoiceChoice For(string name)
        {
            foreach(var choice in All)if(choice.Name==name||choice.Id==name)return choice;
            return All[0];
        }
    }
}
