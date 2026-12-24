namespace Orbita;

// The local voice can answer even when there is no account or internet connection.
internal sealed record VoicePhrases(string Listening,string Retry,string Thanks,string Clock,string Started,
    string Review,string Search,string Account)
{
    internal static VoicePhrases For(string? language)=>language switch{
        "en"=>new("I'm listening.","I didn't catch that. Could you repeat the full request?","You're welcome.","It's",
            "On it.","Please check the request in the panel.","Search sent to","Check your ChatGPT account to start a conversation."),
        "pt"=>new("Estou ouvindo.","Não entendi. Pode repetir o pedido completo?","De nada.","São",
            "Já comecei.","Confira o pedido no painel.","Pesquisa enviada para","Confira sua conta do ChatGPT para conversar."),
        "fr"=>new("Je vous écoute.","Je n'ai pas compris. Pouvez-vous répéter la demande complète ?","Avec plaisir.","Il est",
            "Je m'en occupe.","Vérifiez la demande dans le panneau.","Recherche envoyée à","Vérifiez votre compte ChatGPT pour discuter."),
        "it"=>new("Ti ascolto.","Non ho capito. Puoi ripetere la richiesta completa?","Prego.","Sono le",
            "Ci penso io.","Controlla la richiesta nel pannello.","Ricerca inviata a","Controlla il tuo account ChatGPT per conversare."),
        "de"=>new("Ich höre zu.","Das habe ich nicht verstanden. Bitte wiederhole den ganzen Satz.","Gerne.","Es ist",
            "Ich bin dabei.","Prüfe die Anfrage im Fenster.","Suche gesendet an","Bitte überprüfe dein ChatGPT-Konto für das Gespräch."),
        _=>new("Sí, te escucho.","No entendí bien. ¿Puedes repetir la frase completa?","De nada.","Son las",
            "En marcha.","Revisa la solicitud en el panel.","Búsqueda enviada a","Habilita la cuota incluida en ChatGPT para conversar.")
    };
    internal string ActionReply(string reply)
    {
        if(reply.StartsWith("Búsqueda enviada a ",StringComparison.Ordinal))return Search+" "+reply["Búsqueda enviada a ".Length..];
        return reply switch {
            "En marcha."=>Started,
            "Revisa la solicitud en la isla." or "Revisa el panel."=>Review,
            _=>reply
        };
    }
}
