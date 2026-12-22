using Boekerhouden.Lezer;

// Het leesproces van Sifer. De app start het met --lees en praat ermee over stdin en stdout; met --proef laat het zien wat
// het op dit systeem niet meer kan (procedures §5).
return args switch
{
    ["--lees", ..] => await Leesdienst.Draai(Startopties.Van(args)),
    ["--proef", ..] => Zelfproef.Draai(args),
    _ => Uitleg(),
};

static int Uitleg()
{
    Console.Error.WriteLine("Dit programma hoort bij Sifer en leest documenten; Sifer start het zelf. Controleren of de afscherming werkt: --proef");
    return 2;
}
