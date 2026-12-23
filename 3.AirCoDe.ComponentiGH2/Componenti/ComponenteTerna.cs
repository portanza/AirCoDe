using System.Threading;
using AirCoDe.Aeronautica.Aerodinamica;
using AirCoDe.Aeronautica.Diagnostica;
using AirCoDe.Aeronautica.Riferimenti;
using AirCoDe.Geometria.Ali;
using AirCoDe.Geometria.Riferimenti;
using AirCoDe.Geometria.Unita;
using AirCoDe.Infrastruttura;
using Grasshopper2.Components;
using Grasshopper2.Data.Meta;
using Grasshopper2.Parameters;
using GrasshopperIO;
using Rhino;
using Rhino.Geometry;

namespace AirCoDe.Componenti;

/// <summary>
/// Base comune dei tre componenti delle terne aeronautiche: terra, corpo, vento.
/// </summary>
/// <remarks>
/// Input comuni: origine della terna, scala e lunghezza delle punte; dopo questi ogni terna aggiunge
/// i propri angoli canonici (<see cref="AggiungiAngoli"/>) e li legge in <see cref="CreaTerna"/>.
/// L'ultimo ingresso comune e Label Size; dopo di lui solo quelli aggiunti in seguito (<see cref="AggiungiIngressiInCoda"/>). Terra e corpo hanno, prima di lui, Flight Condition (<see cref="IngressoCondizione"/>): il baricentro si
/// inserisce una volta sola, nel Wind Frame, e le tre terne restano nella stessa origine.
/// Output comuni: il piano della terna, i fusti degli assi (X, Y, Z), le punte delle frecce
/// (coni) e le etichette, tutti con il colore di anteprima della terna.
/// Si disegna nella terna di Rhino (X a sinistra del pilota, Y verso coda, Z in alto).
/// Le convenzioni sono in <see cref="TerneVelivolo"/>; qui c'e solo il cablaggio.
/// Ogni terna ha una lunghezza propria (frazione della scala) cosi, con la stessa scala,
/// le terne nella stessa origine non si sovrappongono.
/// </remarks>
public abstract class ComponenteTerna : ComponenteAirCoDe
{
    #region Nome della terna e posto dei suoi angoli fra gli ingressi

    /// <summary>Indice del primo ingresso riservato agli angoli della terna.</summary>
    protected const int PrimoIngressoAngoli = 3;

    protected ComponenteTerna(string nome, string descrizione) : base(nome, descrizione, "Frames") { }

    protected ComponenteTerna(IReader lettore) : base(lettore) { }

    #endregion

    #region Caratteristiche della singola terna

    /// <summary>Lunghezza degli assi in frazione della scala (terra 1, corpo 0.8, vento 0.65).</summary>
    protected abstract double FrazioneScala { get; }

    /// <summary>
    /// Indice dell'ingresso facoltativo Flight Condition, subito dopo gli angoli; null se la terna non
    /// lo ha (la terna vento, che la condizione di volo la produce).
    /// </summary>
    protected virtual int? IngressoCondizione => null;

    /// <summary>Colore di anteprima di assi, punte ed etichette.</summary>
    protected abstract Eto.Drawing.Color Colore { get; }

    /// <summary>Aggiunge gli ingressi degli angoli canonici, dall'indice <see cref="PrimoIngressoAngoli"/>.</summary>
    protected abstract void AggiungiAngoli(InputAdder inputs);

    /// <summary>Legge gli angoli dagli ingressi e costruisce la terna.</summary>
    protected abstract TernaRiferimento CreaTerna(IDataAccess accesso);

    #endregion

    #region Ingressi e uscite comuni alle tre terne

    /// <inheritdoc />
    protected sealed override void AddInputs(InputAdder inputs)
    {
        /* 0 */ inputs.AddPoint("Origin", "O",
            "Origin of the frame, usually the CG; Rhino origin if not connected.\n(Origine della terna, di solito il baricentro; senza, l'origine di Rhino.)").Set(Point3d.Origin);
        /* 1 */ inputs.AddNumber("Scale", "S",
            "Frame scale in metres, drawn in the Rhino document units; Earth axes are 1, body 0.8 and wind 0.65 of it, so frames at the same origin do not overlap. Connect the airfoil Chord to match it; if empty, 1 m.\n(Scala in metri, disegnata nelle unita del documento Rhino; assi terra 1, corpo 0.8, vento 0.65 della scala, cosi le terne nella stessa origine non si sovrappongono. Collega la Chord del profilo per usare la corda; se vuoto, 1 m.)",
            Access.Item, Requirement.MayBeMissing);
        /* 2 */ inputs.AddNumber("Arrow Size", "Tip",
            "Length of the arrow heads (cones) in metres, e.g. half the root chord; the cone radius is one third of it. If empty, 15% of the axis length.\n(Lunghezza delle punte delle frecce, i coni, in metri, per esempio meta della corda di radice; il raggio del cono e un terzo. Se vuoto, il 15% della lunghezza dell'asse.)",
            Access.Item, Requirement.MayBeMissing);
        /* 3.. */ AggiungiAngoli(inputs);
        /* poi */
        if (IngressoCondizione is not null)
            inputs.AddGeneric("Flight Condition", "FC",
                "Optional: Flight Condition from Wind Frame. The frame takes its origin (the CG) from it, so the CG is entered only once; Origin is then ignored.\n(Facoltativa: Flight Condition del Wind Frame. La terna ne prende l'origine, il baricentro, che cosi si inserisce una volta sola; Origin allora non si usa.)",
                Access.Item, Requirement.MayBeMissing);
        /* poi */ Etichette.AggiungiIngresso(inputs);
        /* in coda */ AggiungiIngressiInCoda(inputs);
    }

    /// <summary>Ingressi propri della terna aggiunti dopo Label Size, <see cref="IngressiInCoda"/> in tutto. Di base nessuno.</summary>
    protected virtual void AggiungiIngressiInCoda(InputAdder inputs) { }

    /// <summary>Quanti ingressi aggiunge <see cref="AggiungiIngressiInCoda"/>.</summary>
    protected virtual int IngressiInCoda => 0;

    /// <inheritdoc />
    protected sealed override void AddOutputs(OutputAdder outputs)
    {
        /* 0 */ outputs.AddPlane("Frame", "F", "Frame as a plane at the origin.\n(La terna come piano nell'origine.)");
        /* 1 */ outputs.AddCurve("Axes", "Ax", "Axes X, Y, Z.\n(Assi X, Y, Z.)", Access.Twig);
        /* 2 */ outputs.AddMesh("Arrow Heads", "Tip", "Arrow heads (cones) of X, Y, Z.\n(Punte delle frecce, coni, di X, Y, Z.)", Access.Twig);
        /* 3 */ outputs.AddDot("Axis Labels", "Lbl",
            "Axis and frame names at the arrow tips, e.g. \"X Body\".\n(Nome dell'asse e della terna sulla punta, per esempio \"X Body\".)", Access.Twig);
        /* 4.. */ AggiungiUscite(outputs);
    }

    /// <summary>Uscite proprie della terna, dopo le quattro comuni (indice 4 in poi). Di base nessuna.</summary>
    protected virtual void AggiungiUscite(OutputAdder outputs) { }

    #endregion

    #region Costruzione della terna e scrittura delle uscite

    /// <summary>
    /// Calcola le uscite proprie della terna, dopo quelle comuni. Di base non fa nulla.
    /// </summary>
    /// <remarks>
    /// Riceve la terna gia costruita, l'origine e le lunghezze nelle unita del documento,
    /// cosi i disegni aggiunti hanno le stesse proporzioni degli assi.
    /// </remarks>
    protected virtual void CompletaUscite(IDataAccess accesso, IDiagnostica diagnostica, TernaRiferimento terna,
        Point3d origine, double lunghezza, double lunghezzaPunta, int altezzaEtichette) { }

    /// <inheritdoc />
    protected sealed override void Esegui(IDataAccess accesso, IDiagnostica diagnostica, CancellationToken annullamento)
    {
        if (LeggiOrigine(accesso, diagnostica) is not Point3d origine) return;
        // La scala si da in metri (vuota = 1 m) e si disegna nelle unita del documento.
        if (!accesso.GetItem(1, out double scalaMetri)) scalaMetri = 1.0;
        if (scalaMetri <= 0.0)
        {
            diagnostica.Avviso("Scala non valida", "La scala della terna deve essere positiva: impostata a 1 m.");
            scalaMetri = 1.0;
        }

        double scala = scalaMetri * UnitaDocumento.UnMetro();

        TernaRiferimento terna = CreaTerna(accesso);
        double lunghezza = FrazioneScala * scala;

        // Metadato "colore di anteprima": GH2 lo legge e disegna l'elemento con quel colore.
        MetaData metadati = MetaData.Empty.Add(StandardNames.Display.Colour, Colore);

        double lunghezzaPunta = LeggiLunghezzaPunta(accesso, diagnostica, lunghezza);

        Curve[] assi = [.. terna.Assi(origine, lunghezza, lunghezzaPunta).Select(asse => (Curve)new LineCurve(asse))];
        Mesh[] punte = terna.PunteFrecce(origine, lunghezza, lunghezzaPunta);
        TextDot[] etichette = terna.Etichette(origine, lunghezza);
        int altezzaEtichette = Etichette.LeggiAltezza(accesso, Parameters.InputCount - 1 - IngressiInCoda, diagnostica);

        accesso.SetItem(0, terna.AlPiano(origine));
        accesso.SetTwig(1, assi, DatiAggiuntivi.Ripeti(assi.Length, metadati), null);
        accesso.SetTwig(2, punte, DatiAggiuntivi.Ripeti(punte.Length, metadati), null);
        Etichette.Scrivi(accesso, 3, etichette, DatiAggiuntivi.Ripeti(etichette.Length, metadati), altezzaEtichette);

        CompletaUscite(accesso, diagnostica, terna, origine, lunghezza, lunghezzaPunta, altezzaEtichette);
    }

    #endregion

    #region Lettura dell'origine e della lunghezza delle punte

    /// <summary>
    /// Origine della terna nelle unita del documento: il baricentro della condizione di volo, se
    /// collegata, altrimenti l'ingresso Origin.
    /// </summary>
    /// <remarks>
    /// Output: null se Origin manca o se a Flight Condition arriva un dato di altro tipo (con errore).
    /// Un filo collegato ma vuoto (Wind Frame senza Vinf) si segnala: la terna starebbe altrimenti
    /// nell'origine di Rhino senza che si capisca perche.
    /// </remarks>
    private Point3d? LeggiOrigine(IDataAccess accesso, IDiagnostica diagnostica)
    {
        if (IngressoCondizione is int indice)
        {
            if (accesso.GetItem(indice, out object dato) && dato is not null)
            {
                if (dato is CondizioneVolo condizione)
                    return CostruttoreAla.PuntoRhino(condizione.PoloMomenti) * UnitaDocumento.UnMetro();

                diagnostica.Errore("Flight Condition", "Collega l'uscita Flight Condition del Wind Frame.");
                return null;
            }

            if (Parameters.Input(indice).Inputs.Count > 0)
                diagnostica.Avviso("Flight Condition", "La condizione di volo e vuota (il Wind Frame la da solo con Vinf): uso Origin.");
        }

        return accesso.GetItem(0, out Point3d origine) ? origine : null;
    }

    /// <summary>
    /// Lunghezza delle punte nelle unita del documento: dall'ingresso Arrow Size (in metri)
    /// o, se vuoto, la frazione predefinita dell'asse.
    /// </summary>
    /// <remarks>
    /// La punta non puo essere piu lunga dell'asse: in quel caso si limita all'asse e si avvisa.
    /// </remarks>
    private static double LeggiLunghezzaPunta(IDataAccess accesso, IDiagnostica diagnostica, double lunghezzaAsse)
    {
        if (!accesso.GetItem(2, out double puntaMetri)) return GeometriaTerne.LunghezzaPuntaPredefinita(lunghezzaAsse);

        if (puntaMetri <= 0.0)
        {
            diagnostica.Avviso("Punta non valida", "La lunghezza delle punte deve essere positiva: uso quella predefinita.");
            return GeometriaTerne.LunghezzaPuntaPredefinita(lunghezzaAsse);
        }

        double punta = puntaMetri * UnitaDocumento.UnMetro();
        if (punta > lunghezzaAsse)
        {
            diagnostica.Avviso("Punta troppo lunga", "Le punte sono piu lunghe degli assi: limitate alla lunghezza dell'asse.");
            return lunghezzaAsse;
        }

        return punta;
    }

    #endregion
}
