namespace AirCoDe.Infrastruttura;

/// <summary>
/// Il comando dato con un pulsante collegato a un ingresso booleano: si esegue una volta, quando il pulsante si rilascia.
/// </summary>
/// <remarks>
/// Al rilascio e non alla pressione: se Rhino si ferma a lavorare con il mouse ancora premuto, il pulsante di Grasshopper non sente il
/// rilascio, resta acceso e il clic dopo non passa piu da falso a vero. Il comando resta in attesa finche non e eseguito, cosi una
/// soluzione annullata a meta non lo perde.
/// </remarks>
internal sealed class ComandoPulsante
{
    private bool _premuto, _inAttesa;

    /// <summary>Da chiamare a ogni calcolo con il valore dell'ingresso. Vero dal rilascio fino a <see cref="Fatto"/>.</summary>
    internal bool DaEseguire(bool premuto)
    {
        _inAttesa |= _premuto && !premuto;
        _premuto = premuto;
        return _inAttesa && !premuto;
    }

    /// <summary>Il comando e stato eseguito, o rifiutato per un errore: per ripeterlo serve un altro clic.</summary>
    internal void Fatto() => _inAttesa = false;
}
