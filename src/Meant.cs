using System.Text.RegularExpressions;

namespace Glide;

/// <summary>What to do with something that was said near the microphone.</summary>
enum Ear { Stop, Act, Aside, Unsure }

/// <summary>What was going on when it was said. Asked: Glide had put a question. Card: a step waits for the user's click. Halted: a task was stopped or broke off a moment ago.</summary>
sealed record Moment(bool Busy = false, string Goal = "", bool Asked = false, bool Card = false, bool Halted = false);

/// <summary>
/// Tells speech meant for Glide from talk between people, on this PC and from the words alone. It leans towards Unsure: then a small model is asked once,
/// and if that does not settle it a running task simply goes on. Nothing here keeps, writes down or passes on what was said.
/// </summary>
static partial class Meant
{
    const RegexOptions I = RegexOptions.IgnoreCase;
    // Words people put in front of a request, in English as spoken in India too. Fix marks those that correct something.
    [GeneratedRegex(@"^(?:(?:uh+|um+|hmm+|erm?|so|okay|ok|oh|ah|well|hey|listen|haan|arre|arey|accha|acha|achha|yaar|please|kindly|just|also|and|then|now|but|alright|all right|simply|quickly|first|firstly|next|do one thing|sorry|yes|yeah|yep|sure|one sec(?:ond)?|only|maybe|(?<fix>actually|no no|no|nope|nahi|wait|instead|rather|(?:stop|cancel|hold on)(?=[,.])))(?:[\s,.!–-]+|$))+", I)] private static partial Regex Lead();
    [GeneratedRegex(@"(?:[\s,]+(?:please|now|na|no|ya|yaar|only|ji|thanks|thank you|okay|ok|(?<!the )right|for me|quickly|once|itself|instead|immediately))+[\s.!?]*$", I)] private static partial Regex Trail();
    [GeneratedRegex(@"^(?:(?:hey|ok|okay|hi|hello|yo|arre|oh|please)[\s,]+)*glide\b[\s,.!:]*(.*)$", I | RegexOptions.Singleline)] private static partial Regex Called();
    [GeneratedRegex(@"^(?:is|isn'?t|was|wasn'?t|has|hasn'?t|can|can'?t|cannot|could|does|doesn'?t|did|didn'?t|will|won'?t|would|just|says?|said|keeps?|kept|got|gets|gave|never|always|and|or|itself|app|software|thing|over|path|along|through|down|by)\b", I)] private static partial Regex About();
    [GeneratedRegex(@"^(.+?)[\s,]+glide[\s.!?]*$", I | RegexOptions.Singleline)] private static partial Regex CalledLast();

    // ---- stopping -----------------------------------------------------------------------------------------------------
    /// <summary>A stop and nothing else. Read with the punctuation taken out.</summary>
    [GeneratedRegex(@"^(?:(?:okay|ok|hey|oh|no|nope|please|glide|just|arre|yaar|wait|now|sorry|actually|(?:can|could|would|will) you(?: please)?|you can|i said|i told you to)\s+)*(?:(?:stop|cancel|abort|halt|freeze|quit|enough|ruko|rukho|ruk ja(?:o)?|bas(?: karo)?|band karo|roko|rok do|rehne do|chh?odo|never ?mind|forget (?:it|that)|leave it|hold on|hang on|wait)(?:\s+(?:it|that|this|there|here|now|right|everything|all|immediately|at once|the task|the work|what you(?:'?re| are) doing|doing(?: (?:it|that|this))?|working|typing|clicking|scrolling|drawing|moving(?: the (?:mouse|pointer))?|please|glide|yaar|karo|na|already|okay|ok|completely|it all))*(?:\s+|$))+$", I)] private static partial Regex Lone();
    /// <summary>Stop as part of ordinary talk: stopping by, a bus stop, telling a child to stop crying.</summary>
    [GeneratedRegex(@"\b(?:don'?t|do not|never|didn'?t|won'?t|can'?t|cannot) (?:\w+ )?stop\b|\bstop(?:ping|ped|s)?\s+(?:by|at|over|off|outside|near|for (?:a|an|some|lunch|petrol|gas|tea|chai|coffee|dinner))\b|\b(?:bus|full|pit|next|last) stop\b|^stop\s+(?!(?:do|work|typ|click|scroll|play|draw|mov|watch|search|open|record|download|read|look|writ|copy)ing\b)\w+ing\b", I)] private static partial Regex StopTalk();
    [GeneratedRegex(@"^(?:no|nope|nah|nahi|don'?t|do not|don'?t do (?:it|that)|do not do (?:it|that)|mat karo|deny|reject)(?:[\s,.!]+(?:no|nope|nahi|don'?t|do it|do that|please|thanks|thank you|glide))*[\s.!]*$", I)] private static partial Regex Refusal();
    [GeneratedRegex(@"^(?:yes|yeah|yep|ok|okay|sure|allow|allowed?(?: it)?|go ahead|do it|haan|confirm|approve|send it)(?:[\s,.!]+(?:yes|yeah|okay|please|go ahead|do it|allow|allow it|glide))*[\s.!]*$", I)] private static partial Regex Agree();
    /// <summary>Sounds like a yes. It never allows anything: with other people in the room, only a click can.</summary>
    public static bool Agrees(string said) => Agree().IsMatch(said.Trim());

    // ---- talk between people ------------------------------------------------------------------------------------------
    [GeneratedRegex(@"^(?:yes+|yeah|yep|ok|okay|hmm+|mm+|uh[ -]?huh|right|sure|fine|good|great|nice|cool|perfect|thanks|thank you(?: so much| very much)?|wow|haan(?: ?ji)?|ji|accha|acha|achha|th[ei]+k hai|correct|exactly|no+|nope|nah|nahi|what|sorry|hello|hi|hey|bye|bye bye|done|lol|haha|oh+|ah+|come|coming|one (?:second|minute|sec|min)|just (?:a|one) (?:second|minute|sec|min)|ek minute|really|seriously|i see|got it|of course|good morning|good night|you)(?:[\s,.!?]+(?:yes|yeah|ok|okay|hmm+|right|thanks|thank you|no|hello|haan|accha|bye|glide|good|great))*[\s.!?]*$", I)] private static partial Regex Murmur();
    [GeneratedRegex(@"^(?:(?:continue|carry on|go on|go ahead|resume|keep going|keep at it|proceed|try again|do it again|finish it|finish the task|pick up where you left off|aage badho|chalu rakho)(?:[\s,.!]+(?:please|glide|with (?:it|that|the task)|then|now|from there))*)[\s.!]*$", I)] private static partial Regex Onward();
    public static bool GoesOn(string said) => Onward().IsMatch(Lead().Replace(said.Trim(), "").Trim());
    const string Kin = @"mom|mum|mummy|mumma|mama|papa|dad|daddy|amma|appa|ammi|abbu|bhaiya|bhai|didi|beta|beti|uncle|aunty|auntie|sir|madam|ma'?am|dude|bro|buddy|guys|honey|darling|jaan|anna|akka|nana|nani|dada|dadi|sweetie|babe|kids";
    [GeneratedRegex(@"^(?:(?:hey|hi|hello|ok|okay|arre|no|yes|sorry|thanks|thank you)[\s,]+)*(?:" + Kin + @")\b(?!'s)(?:[\s,]|$)|,\s*(?:" + Kin + @")[\s.!?]*$|\b(?:bhai|bhaiya|didi|beta|beti|dude|bro|guys|babe)[\s.!?]*$", I)] private static partial Regex ToKin();
    [GeneratedRegex(@"^([A-Z][a-z]{2,}),\s")] private static partial Regex ToName();
    // Things in a room, not on a screen. "The window" could be either, so it is left open.
    const string Room = @"door|doors|gate|fan|fans|lights?|lamp|bulb|ac|a\.c\.|air ?con(?:ditioner)?|cooler|tv|telly|television|gas|stove|oven|cooker|geyser|heater|tap|water|tea|chai|coffee|food|lunch|dinner|breakfast|snacks?|fridge|cupboard|drawer|bag|bags|keys?|bike|bottle|glass|plate|plates|spoon|milk|curtains?|bed|sofa|chair|baby|dog|cat|shoes?|clothes|umbrella|charger|remote|salt|sugar|rice|dal|roti|sabzi|vegetables|parcel|laundry|dishes|garbage|trash|bin|switch board|motor|darwaza|pankha|batti|paani|pani|khana|doodh|sabji";
    [GeneratedRegex(@"^(?:can you |could you |will you |would you |please |you )*(?:open|close|shut|lock|unlock|turn (?:on|off)|turn|switch (?:on|off)|switch|put (?:on|off|away|down)|put|on|off|bring|pass|give|get|take|fetch|hold|wash|clean|eat|drink|pour|boil|heat|make|have|feed|carry|leave|hang|answer|add|start|stop|plug in|charge|keep|lay|serve)\s+(?:(?:me|us|him|her|them|it|the|a|an|some|that|this|those|these|my|your|our|his|more|one|two|little|bit|of|glass|cup|on|off|out|in|up|down|small|big|front|back|main|hot|cold|kitchen|bedroom|bathroom|living room|car)\s+)*(?:" + Room + @")(?:\s+(?:on|off|down|up|away|back|aside|please|now|also|too|ya|na|yaar|once|for me|for him|for her|open|closed|outside|inside|properly|there|here|in the \w+|on the table|off))*[\s.!?]*$", I)] private static partial Regex InRoom();
    [GeneratedRegex(@"\b(?:" + Room + @")\s+(?:kholo|khol do|band karo|band kar do|chalao|chala do|lao|le aao|de do|laga do|bana do|garam karo)\b", I)] private static partial Regex InRoomHindi();
    [GeneratedRegex(@"\b(?:how are you|how'?s it going|how was your|where are you|where were you|when are you|when will you|what are you (?:wearing|cooking|eating|making|up to)|what do you want|what did you (?:eat|do|say)|did you (?:eat|have|take|call|sleep|finish your|go|bring|pay|meet|see (?:him|her|them))|have you (?:eaten|had|taken|seen (?:him|her|them)|met)|are you (?:coming|going|hungry|okay|ok|free|ready|mad|serious|sure|home|there|sleeping|listening to me)|(?:call|text|ring|phone|meet|pick|drop|wait for|bring|send|help) (?:him|her|them|us)\b|(?:call|text|ring|phone|meet|bring|wait for|send|pass) me\b|(?:tell|ask) (?:him|her|them|your|my)\b|call you (?:back|later)|talk to you|see you|love you|miss you|take care|come (?:here|home|inside|fast|on|back|down|eat|and)|go (?:home|outside|away|to (?:sleep|bed|school|college|office|work|the (?:shop|market|store|gym|park|doctor))|and (?:sleep|eat|play|study|wash|get|bring))|get (?:up|ready|dressed|lost|out of)|sit down|stand up|be quiet|keep quiet|shut up|hurry up|let'?s (?:go|eat|see|leave)|let me (?:see|think|finish|check)|play (?:outside|with (?:your|him|her|them|me|the kids))|wash your|do your homework|on the phone|in a meeting|(?:for|have) (?:lunch|dinner|breakfast)|like and subscribe|hit the (?:bell|like)|link in the description|don'?t forget to subscribe|thanks for watching)\b|^(?:what|who|whose|when)'?s? ?(?:is )?(?:for (?:dinner|lunch|breakfast)|at the door|coming (?:today|tomorrow|tonight)|calling)\b|\bsubscribe to (?:my|our|the) channel\b", I)] private static partial Regex Chat();
    /// <summary>How people begin when they tell somebody something.</summary>
    [GeneratedRegex(@"^(?:i (?:think|thought|know|knew|don'?t|didn'?t|was|am|had|have|guess|told|said|just|can'?t|couldn'?t|could|feel|love|hate|like|saw|heard|went|got|never|always|really|forgot|remember|hope|will|won'?t|used to|spoke|met|asked|was going to|am going to)\b|i'?m\b|i'?ve\b|i'?ll\b|i'?d (?:say|rather not|never)\b|we (?:were|are|went|had|have|should|could|will|can|did|don'?t|didn'?t|got|met|used)\b|we'?(?:re|ve|ll)\b|(?:he|she|they)(?:'?(?:s|re|ve|ll|d))?\b|(?:my|his|her|their|our) \w+ (?:is|was|has|said|told|will|went|came|called|wants?|needs?|\w+ed)\b|it'?s (?:raining|hot|cold|late|okay|ok|fine|so|too|been|not fair|his|her)\b|it was\b|that'?s (?:so|what|why|how|great|nice|good|funny|crazy|true|not true|okay|fine|awesome)\b|that was\b|there (?:was|were)\b|you (?:know|were|are|should have|never|always|said|told|look|must be)\b|you'?re\b|because\b|remember when\b|do you (?:remember|want|think|like|have|need)\b|did you know\b|guess what\b|honestly\b|basically\b|anyway\b|apparently\b|(?:how|what) about you\b)", I)] private static partial Regex Telling();

    // ---- requests to a computer ---------------------------------------------------------------------------------------
    [GeneratedRegex(@"^(?:open|close|shut|click|double[ -]?click|right[ -]?click|type|write|scroll|search|google|find|show|play|pause|resume|unpause|switch|copy|paste|cut|undo|redo|send|reply|forward|read|summari[sz]e|explain|translate|delete|remove|erase|drag|select|press|hit|tap|zoom|mute|unmute|save|download|upload|attach|refresh|reload|minimi[sz]e|maximi[sz]e|launch|start|run|take me|take a screenshot|turn|set|add|create|make|draw|paint|redraw|sketch|circle|highlight|underline|point|hide|bring up|pull up|bring|navigate|visit|check|look (?:up|for|at (?:this|the) (?:page|screen|tab))|tell me|give me|get me|find me|help me|teach me|remind me|notify me|alert me|let me know|watch|clear|increase|decrease|raise|lower|enter|submit|fill|sort|filter|compare|count|list|calculate|compute|work out|order|book|buy|schedule|rename|move|put|arrange|split|answer|compose|draft|skip|rewind|fast forward|reopen|restart|toggle|enable|disable|change|replace|update|edit|use|try|pick|choose|repeat|untick|tick|uncheck|go (?:to|back|forward|up|down|on|full ?screen|there)|next|previous|volume|louder|quieter|full ?screen|dark mode|new tab|stop (?:watching|waiting|playing|recording|the)|cancel the|cancel my|on the|off the|on it|off it)\b", I)] private static partial Regex Asks();
    [GeneratedRegex(@"\b(?:kholo|khol do|chalao|chala do|dikhao|dikha do|bajao|likho|likh do|dhundo|dhoondo|(?:scroll|search|click|open|close|play|pause|download|type|select|copy|delete|send|mute|refresh|zoom|band|chalu|bada|chota) (?:karo|kar do|kariye|karna|kijiye))\b", I)] private static partial Regex AsksHindi();
    [GeneratedRegex(@"^(?:can|could|would|will) you\s+(?:also |just |please |kindly |quickly )*|^(?:i (?:want|need|would like) you to|i'?d like you to|you (?:have|need) to|try to|please|is it possible to|i am (?:asking|telling) you to)\s+", I)] private static partial Regex Polite();
    [GeneratedRegex(@"^(?:i (?:want|need|have|would like) to|i wanna|i'?d like to|we (?:want|need|have) to|let'?s)\s+", I)] private static partial Regex Wish();
    [GeneratedRegex(@"\b(?:this|that|the|current|new|next|previous|other|first|second|last) (?:page|tab|window|screen|video|article|song|episode|season|button|link|menu|site|website|result|results|email|mail|file|folder|app|picture|image|document|list|cart|column|field|box|one)\b|\b(?:screen|cursor|browser|desktop|screenshot|bookmark|homepage|youtube|google|gmail|wikipedia|chrome|paint|calculator|excel|spotify|netflix|website)\b", I)] private static partial Regex OnScreen();
    /// <summary>Choosing between things: only of use to a task that is running.</summary>
    [GeneratedRegex(@"\b(?:one|ones|first|second|third|fourth|fifth|last|other|next|previous|top|bottom|left|right|middle|red|blue|green|yellow|black|white|pink|orange|bigger|smaller|larger|shorter|longer|cheaper|cheapest|newest|latest|oldest|season|episode|page|number|chapter|part|size|colou?r|tab|version|in (?:chrome|edge|paint|english|hindi)|on (?:youtube|google|wikipedia))\b|\d", I)] private static partial Regex Picks();
    /// <summary>A whole statement, with a verb of its own: "the red car is here" tells something, "the red one" picks something.</summary>
    [GeneratedRegex(@"\b(?:is|isn'?t|are|aren'?t|was|wasn'?t|were|has|have|had|will|won'?t|would|can|can'?t|could|do|does|don'?t|did|didn'?t|must|came|comes?|went|goes|got|gets|said|says|told|took|takes|gave|made|makes|(?<!the )left|broke|fell|kept|wants?|needs?|lives?|works?|costs?|starts?|ends?|looks|\p{L}{3,}ed|we|he|she|they|you|my|his|her|our|their)\b|'s\b|\b(?:o'?clock|am|pm|rupees|lakhs?|crores?|kilos?|kg|years?|minutes?|hours?|days?|people|kids|marks|percent)\b", I)] private static partial Regex Tells();
    [GeneratedRegex(@"\b(?:i meant|i mean|i said|not (?:that|this|the|those)|wrong (?:one|page|tab|video|button|link|song|place|person)|the other (?:one|tab|page|window)|make (?:it|that) |instead of|that'?s (?:wrong|not (?:it|right|what i (?:asked|meant|wanted)))|you (?:missed|forgot|clicked|opened|typed|skipped))\b", I)] private static partial Regex Mends();
    [GeneratedRegex(@"^(?:what|what'?s|which|who|where|where'?s|why|how|when|is|are|does|do|did|can|could|should)\b", I)] private static partial Regex Asking();
    [GeneratedRegex(@"[,.;!?]\s*(?:so |and |then |now |but |please |just )*([^,.;!?]+)")] private static partial Regex Clauses();

    /// <summary>Decides from the words and the moment. Never calls anything, never remembers anything.</summary>
    public static Ear Judge(string said, Moment m)
    {
        var t = Regex.Replace(said.Replace('’', '\''), @"\s+", " ").Trim(); if (!t.Any(char.IsLetterOrDigit)) return Ear.Aside;
        if (Lone().IsMatch(Regex.Replace(t, @"[^\p{L}\p{N}' ]+", " ").Trim() is var bare ? Regex.Replace(bare, " +", " ") : "")) return m.Busy || m.Card || !Regex.IsMatch(t, @"^\W*(?:wait|hold on|hang on|leave it)\W*$", I) ? Ear.Stop : Ear.Aside;
        if (m.Card && Refusal().IsMatch(t)) return Ear.Stop; if (m.Card && Agree().IsMatch(t)) return Ear.Aside;

        bool called = false;
        if (Called().Match(t) is { Success: true } c) { t = c.Groups[1].Value.Trim(); if (t == "") return Ear.Aside; if (About().IsMatch(t)) return Ear.Aside; called = true; }
        else if (CalledLast().Match(t) is { Success: true } d && (Asks().IsMatch(Lead().Replace(d.Groups[1].Value, "")) || Polite().IsMatch(d.Groups[1].Value))) { t = d.Groups[1].Value.Trim(); called = true; }

        if (Onward().IsMatch(Lead().Replace(t, "").Trim())) return m.Halted || m.Asked ? Ear.Act : called && !m.Busy ? Ear.Act : Ear.Aside;
        // An answer to Glide's own question can be as short as "yes" or "the second one".
        if (m.Asked && t.Split(' ').Length <= 8 && !Chat().IsMatch(t) && !ToKin().IsMatch(t) && !Telling().IsMatch(t)) return Ear.Act;
        if (Murmur().IsMatch(t)) return Ear.Aside;
        if (called) return Ear.Act;
        if (StopTalk().IsMatch(t) || ToKin().IsMatch(t)) return Ear.Aside;

        var lead = Lead().Match(t); bool fix = lead.Groups["fix"].Success; var core = Trail().Replace(t[lead.Length..], "").Trim(' ', ',', '.', '!'); if (core == "") return Ear.Aside;
        if (InRoom().IsMatch(core) || InRoomHindi().IsMatch(core)) return Ear.Aside;
        bool named = ToName().IsMatch(core) && !OnScreen().IsMatch(core.Split(',')[0]); // "Priya, open the file"
        if (Chat().IsMatch(core)) return Later(core) ? Ear.Unsure : Ear.Aside;
        if (AsksHindi().IsMatch(core) && core.Split(' ').Length <= 9) return named ? Ear.Unsure : Ear.Act;
        if (Regex.IsMatch(core, @"^(?:open|close|shut) (?:the |that )?windows?$", I)) return Ear.Unsure;
        if (m.Busy && Mends().IsMatch(core) && !Telling().IsMatch(core)) return Ear.Act;
        if (m.Busy && Regex.IsMatch(core, "^i (?:meant|mean|said)\\b", I)) return Ear.Act;
        if (Telling().IsMatch(core)) return Later(core) ? Ear.Unsure : Ear.Aside;

        bool yours = Regex.IsMatch(core, @"\byour\b(?! (?:text )?box| arrow| pointer)", I);
        if (Asks().IsMatch(core)) return named || yours ? Ear.Unsure : Ear.Act;
        if (Polite().Match(core) is { Success: true } p) { var rest = core[p.Length..]; return InRoom().IsMatch(rest) ? Ear.Aside : Asks().IsMatch(rest) && !yours && !named ? Ear.Act : Ear.Unsure; }
        if (Wish().Match(core) is { Success: true } w) { var rest = core[w.Length..]; return InRoom().IsMatch(rest) ? Ear.Aside : Asks().IsMatch(rest) && OnScreen().IsMatch(rest) ? Ear.Act : Asks().IsMatch(rest) ? Ear.Unsure : Ear.Aside; }
        if (Quick.Answer(core) != null) return m.Busy ? Ear.Unsure : Ear.Act;
        if (Asking().IsMatch(core)) return !m.Busy && OnScreen().IsMatch(core) && !Regex.IsMatch(core, @"\b(?:we|us|our|he|she|they)\b", I) ? Ear.Act : Ear.Unsure;
        // "No, the second one" or "the blue one" changes a running task. Without one it means nothing to Glide.
        if (m.Busy && core.Split(' ').Length <= 7 && Picks().IsMatch(core) && !Tells().IsMatch(core) && (fix || Regex.IsMatch(core, @"^(?:the|not|in|on|at|with|without|only|season|episode|page|number|chapter|\d)\b", I))) return Ear.Act;
        return Ear.Unsure;
    }
    /// <summary>"He sent a file yesterday, open it": talk that ends in a request.</summary>
    static bool Later(string s) => Clauses().Matches(s).Any(c => c.Groups[1].Value.Trim() is var x && Asks().IsMatch(x) && !InRoom().IsMatch(x) && !Chat().IsMatch(x));

    /// <summary>Stops where people pause to think. What follows belongs to it.</summary>
    [GeneratedRegex(@"(?:[,:;–-]|\.\.\.|…|\b(?:and|or|then|but|the|a|an|my|to|for|with|about|of|in|on|from|into|by|called|named|saying|say|that says|search for|open|play|type|find|actually|i mean|because|if|when|until|also))[\s.]*$", I)] private static partial Regex Dangles();
    /// <summary>"No, open the other": it takes the place of what was just said and is never the rest of it.</summary>
    public static bool Corrects(string said) => Lead().Match(said.Trim()) is { Success: true } m && m.Groups["fix"].Success && m.Length < said.Trim().Length;
    /// <summary>The request without the "no" or "actually" before it. With nothing running there is nothing to correct.</summary>
    public static string Bare(string said) => Corrects(said) ? said.Trim()[Lead().Match(said.Trim()).Length..].Trim() : said;
    public static bool Unfinished(string said) => Dangles().IsMatch(said.Trim()) && !Regex.IsMatch(said, @"[!?]\s*$");

    public static void SelfTest()
    {
        Moment idle = new(), busy = new(true, "play Dark season 1 episode 3"), asked = new(Asked: true), card = new(true, "send Ana the message", Card: true), halted = new(Halted: true);
        (string Say, Moment M, Ear Want)[] c = [
            // Stopping: at once when it stands alone, not when it is part of something else.
            ("stop", busy, Ear.Stop), ("Stop!", busy, Ear.Stop), ("stop stop stop", busy, Ear.Stop), ("Okay, stop.", busy, Ear.Stop), ("Glide, stop", busy, Ear.Stop), ("no no stop it", busy, Ear.Stop), ("please stop now", busy, Ear.Stop), ("can you stop", busy, Ear.Stop), ("cancel", busy, Ear.Stop), ("cancel that", busy, Ear.Stop), ("never mind", busy, Ear.Stop), ("wait", busy, Ear.Stop), ("hold on", busy, Ear.Stop), ("enough", busy, Ear.Stop),
            ("ruko", busy, Ear.Stop), ("bas", busy, Ear.Stop), ("arre ruk jao yaar", busy, Ear.Stop), ("band karo", busy, Ear.Stop), ("stop what you are doing", busy, Ear.Stop), ("I said stop", busy, Ear.Stop), ("leave it", busy, Ear.Stop), ("wait", idle, Ear.Aside),
            ("I'll stop by later", busy, Ear.Aside), ("I will stop by later", busy, Ear.Aside), ("we can stop at the shop on the way", busy, Ear.Aside), ("stop by when you are free", busy, Ear.Aside), ("don't stop", busy, Ear.Aside), ("stop crying", busy, Ear.Aside), ("stop shouting please", busy, Ear.Aside), ("the next stop is ours", busy, Ear.Aside), ("it never stops raining here", busy, Ear.Unsure), ("stop the video", busy, Ear.Act), ("stop typing", busy, Ear.Stop), ("stop watching", idle, Ear.Act), ("stop playing", busy, Ear.Act), ("stop, open youtube instead", busy, Ear.Act),
            // One word, and murmurs, while a task runs: it keeps going.
            ("yes", busy, Ear.Aside), ("okay", busy, Ear.Aside), ("hmm", busy, Ear.Aside), ("uh huh", busy, Ear.Aside), ("haan", busy, Ear.Aside), ("theek hai", busy, Ear.Aside), ("thank you", busy, Ear.Aside), ("no", busy, Ear.Aside), ("hello?", busy, Ear.Aside), ("keep going", busy, Ear.Aside), ("...", busy, Ear.Aside),
            ("yes", asked, Ear.Act), ("the second one", asked, Ear.Act), ("Ana", asked, Ear.Act), ("no", asked, Ear.Act), ("dinner is ready", asked, Ear.Act), ("mummy, one minute", asked, Ear.Aside), ("continue", halted, Ear.Act), ("okay carry on", halted, Ear.Act), ("continue", busy, Ear.Aside),
            // A card is waiting: a no refuses, a yes never allows.
            ("no", card, Ear.Stop), ("don't do it", card, Ear.Stop), ("yes", card, Ear.Aside), ("go ahead", card, Ear.Aside), ("yes, allow it", card, Ear.Aside),
            // Changing a running task.
            ("no, the second one", busy, Ear.Act), ("not that one", busy, Ear.Act), ("I meant season 2", busy, Ear.Act), ("actually play From instead", busy, Ear.Act), ("no no, episode four", busy, Ear.Act), ("the blue one", busy, Ear.Act), ("and then pause it", busy, Ear.Act), ("also add Silo to my list", busy, Ear.Act), ("make it full screen", busy, Ear.Act), ("wrong tab", busy, Ear.Act), ("the video on the right", busy, Ear.Act), ("the third one from the left", busy, Ear.Act), ("the last exam was very tough", busy, Ear.Unsure), ("no there are only three left", busy, Ear.Unsure), ("the wifi password is Tiger4821", busy, Ear.Unsure), ("the red car is outside", busy, Ear.Unsure), ("not in English, in Hindi", busy, Ear.Act), ("on YouTube, not Netflix", busy, Ear.Act), ("wait, open the other tab", busy, Ear.Act),
            // Requests, English as spoken in India among them.
            ("open YouTube", idle, Ear.Act), ("Glide, what is on this page", busy, Ear.Act), ("hey Glide how much is it", idle, Ear.Act), ("kindly open the Gmail", idle, Ear.Act), ("do one thing, open Wikipedia only", idle, Ear.Act), ("just put that video on pause na", idle, Ear.Act), ("off the music yaar", idle, Ear.Act), ("scroll down once", idle, Ear.Act), ("can you please search cheap flights to Pune", idle, Ear.Act), ("I want to open the second result", idle, Ear.Act), ("youtube kholo", idle, Ear.Act), ("neeche scroll karo", busy, Ear.Act), ("this page ko refresh kar do", idle, Ear.Act), ("tell me when the download finishes", idle, Ear.Act), ("what does this page say about refunds", idle, Ear.Act), ("what is 18 percent of 2450", idle, Ear.Act), ("add milk to my list", idle, Ear.Act), ("draw a dog in Paint", idle, Ear.Act), ("turn off dark mode", idle, Ear.Act), ("open the article about coffee", idle, Ear.Act), ("search for water bottles", idle, Ear.Act),
            // Talk between people, with words that sound like orders.
            ("open the door", busy, Ear.Aside), ("can you turn off the fan", busy, Ear.Aside), ("please close the kitchen door", idle, Ear.Aside), ("off the lights ya", idle, Ear.Aside), ("on the geyser please", idle, Ear.Aside), ("pankha band karo", busy, Ear.Aside), ("bring me some water", busy, Ear.Aside), ("put the bag down", busy, Ear.Aside), ("can you pass me the salt", idle, Ear.Aside), ("make some tea", busy, Ear.Aside), ("mummy, open the door", busy, Ear.Aside), ("play outside", busy, Ear.Aside), ("call me when you reach", busy, Ear.Aside), ("tell him to send the file", busy, Ear.Aside), ("go to sleep", busy, Ear.Aside),
            ("I think it is going to rain", busy, Ear.Aside), ("she said the meeting is at five", busy, Ear.Aside), ("how are you", busy, Ear.Aside), ("did you eat lunch", busy, Ear.Aside), ("what's for dinner", idle, Ear.Aside), ("I'm on the phone", busy, Ear.Aside), ("Glide is really fast", busy, Ear.Aside), ("I told him Glide can do it", busy, Ear.Aside), ("come here once", busy, Ear.Aside), ("Dark is such a good show", busy, Ear.Unsure), ("don't forget to like and subscribe", busy, Ear.Aside), ("bhaiya two kilo potatoes", busy, Ear.Aside), ("let me see", busy, Ear.Aside), ("I have a meeting tomorrow", busy, Ear.Aside),
            // Could be either. A small model is asked once; a running task goes on meanwhile.
            ("close the window", busy, Ear.Unsure), ("Priya, open the file", busy, Ear.Unsure), ("he sent a file yesterday, open it", busy, Ear.Unsure), ("how much is it", busy, Ear.Unsure), ("the traffic is terrible today", busy, Ear.Unsure), ("check your phone", busy, Ear.Unsure)];
        int bad = 0; foreach (var (say, m, want) in c) { var got = Judge(say, m); if (got != want) { bad++; Console.WriteLine($"FAIL meant: \"{say}\"{(m.Busy ? " (busy)" : "")} -> {got}, expected {want}"); } }
        Console.WriteLine($"who was meant {c.Length - bad}/{c.Length}");
        (string Say, bool Open)[] u = [("open the article about", true), ("search for", true), ("reply to Sam and say,", true), ("play Dark and", true), ("open YouTube", false), ("what is this?", false), ("scroll down", false), ("turn it on", true)]; int off = 0; foreach (var (say, want) in u) if (Unfinished(say) != want) { off++; Console.WriteLine($"FAIL unfinished: \"{say}\""); }
        (string Say, bool Fix)[] f = [("no, open Silo", true), ("actually make it blue", true), ("coffee", false), ("and pause it", false), ("no", false), ("November rain", false)]; foreach (var (say, want) in f) if (Corrects(say) != want) { off++; Console.WriteLine($"FAIL corrects: \"{say}\""); }
        if (Bare("no, click Silo (2023)") != "click Silo (2023)" || Bare("open YouTube") != "open YouTube" || Bare("no") != "no") { off++; Console.WriteLine("FAIL bare request"); }
        Console.WriteLine($"mid-sentence pauses {u.Length + f.Length - off}/{u.Length + f.Length}");
    }
}
