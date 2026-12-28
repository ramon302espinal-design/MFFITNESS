using System;
using System.Collections.Generic;
using System.Data;
using CORE;
using DL;

namespace BLL
{
    /// <summary>Caja del POS para el panel de administración de la web.</summary>
    public class CajaWebBLL
    {
        private readonly CajaBLL caja = new CajaBLL();
        private readonly CajaDAL dal = new CajaDAL();

        public Dictionary<string, object?> Estado()
        {
            DataRow? abierta = dal.ObtenerCajaAbierta();
            if (abierta == null)
            {
                return new Dictionary<string, object?>
                {
                    ["ok"] = true,
                    ["abierta"] = false,
                    ["estado"] = "CERRADA",
                    ["usuario"] = null,
                    ["montoInicial"] = 0,
                    ["ingresosSesion"] = 0,
                    ["egresosSesion"] = 0,
                    ["balance"] = 0,
                    ["ingresosDia"] = caja.IngresosNetosDelDia(),
                    ["ingresosMes"] = caja.IngresosNetosMes(),
                };
            }

            return new Dictionary<string, object?>
            {
                ["ok"] = true,
                ["abierta"] = true,
                ["estado"] = "ABIERTA",
                ["usuario"] = abierta.Table.Columns.Contains("Usuario") ? abierta["Usuario"]?.ToString() : null,
                ["montoInicial"] = caja.ObtenerMontoInicial(),
                ["ingresosSesion"] = caja.IngresosNetosSesion(),
                ["egresosSesion"] = caja.EgresosOperativosSesion(),
                ["balance"] = caja.BalanceActual(),
                ["ingresosDia"] = caja.IngresosNetosDelDia(),
                ["ingresosMes"] = caja.IngresosNetosMes(),
            };
        }

        public Dictionary<string, object?> Abrir(decimal montoInicial, string usuario)
        {
            if (montoInicial <= 0) throw new Exception("El monto inicial de la caja debe ser mayor a 0.");
            string quien = (usuario ?? "").Trim();
            if (quien.Length < 2) throw new Exception("Indica quién abre la caja.");

            caja.AbrirCajaSeguro(montoInicial, quien);
            AppEventos.CajaCambiada();
            var estado = Estado();
            estado["mensaje"] = $"Caja abierta por {quien}.";
            return estado;
        }
    }
}
