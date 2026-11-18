using System;

namespace CORE
{
    /// <summary>
    /// Reglas SSOT de mora en financiamiento (pnlIntereses + WhatsApp + evidencia).
    /// Gracia: días 1–2 vencidos sin cargo. Desde día 3: N × moraDiaria.
    /// </summary>
    public static class MoraFinanciamientoHelper
    {
        /// <summary>Días de gracia tras el vencimiento antes de generar mora.</summary>
        public const int DiasGracia = 3;

        /// <summary>Mora diaria por defecto (RD$) si no se personaliza.</summary>
        public const decimal MoraDiariaDefault = 50m;

        /// <summary>
        /// Mora potencial / acumulada a la fecha.
        /// Día 3 vencido → 1×moraDiaria; día 4 → 2×… MoraHoy = moraDiaria cuando aplica.
        /// </summary>
        public static bool TryCalcular(
            int diasVencido,
            decimal moraDiaria,
            out decimal moraHoy,
            out decimal moraAcumulada)
        {
            moraHoy = 0m;
            moraAcumulada = 0m;

            if (moraDiaria <= 0m)
                return false;

            if (diasVencido < DiasGracia)
                return false;

            int diasConMora = diasVencido - (DiasGracia - 1);
            if (diasConMora <= 0)
                return false;

            moraHoy = decimal.Round(moraDiaria, 2, MidpointRounding.AwayFromZero);
            moraAcumulada = decimal.Round(diasConMora * moraDiaria, 2, MidpointRounding.AwayFromZero);
            return true;
        }

        /// <summary>Mora potencial de una cuota a la fecha (0 si no aplica).</summary>
        public static decimal CalcularPotencial(
            DateTime fechaVencimiento,
            bool activarMora,
            decimal moraDiaria,
            DateTime hoy)
        {
            if (!activarMora || moraDiaria <= 0m)
                return 0m;

            int diasVencido = (hoy.Date - fechaVencimiento.Date).Days;
            return TryCalcular(diasVencido, moraDiaria, out _, out decimal acum) ? acum : 0m;
        }

        public static decimal NormalizarMoraDiaria(decimal? valor)
        {
            if (!valor.HasValue || valor.Value <= 0m)
                return MoraDiariaDefault;

            return decimal.Round(valor.Value, 2, MidpointRounding.AwayFromZero);
        }
    }
}
