using AirCoDe.Aeronautica.Geometria;

namespace AirCoDe.Aeronautica.Ali;

/// <summary>
/// Una sezione dell'ala gia collocata nello spazio, in terna OpenVSP.
/// </summary>
/// <remarks>
/// Input: prodotta da <see cref="CalcolatoreSezioniAla"/>.
/// Output: tutto cio che serve per disegnare il profilo della sezione: bordo d'entrata,
/// corda, e i due versori del piano del profilo (corda e spessore). Il profilo si trova nel
/// piano verticale parallelo al volo (XZ), come in OpenVSP con i profili non ruotati sul diedro.
/// </remarks>
public sealed record SezioneAla(
    /* 0 = radice, poi una per pannello. */
    int Indice,
    /* Bordo d'entrata dopo twist e incidenza. */
    Punto3D BordoEntrata,
    /* Bordo d'uscita: BordoEntrata + Corda * DirezioneCorda. */
    Punto3D BordoUscita,
    double Corda,
    /* Svergolamento della sezione, senza l'incidenza dell'ala. */
    double TwistGradi,
    /* Versore dal bordo d'entrata al bordo d'uscita. */
    Vettore3D DirezioneCorda,
    /* Versore perpendicolare alla corda, verso l'estradosso. */
    Vettore3D DirezioneSpessore,
    /* File del profilo, o null. */
    string? Profilo);
