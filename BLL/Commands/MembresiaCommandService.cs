using CORE;
using CORE.Commands;

namespace BLL.Commands
{
    public static class MembresiaCommandService
    {
        public static CommandResult PagarMembresia(
            int clienteId,
            int planId,
            decimal monto,
            string metodo,
            string concepto,
            DateTime fechaVencimiento,
            string? usuario = null)
        {
            try
            {
                var bll = new MembresiaBLL();
                var plan = new PlanBLL().ObtenerPlan(planId);
                if (plan != null && PlanNombres.EsParcial(plan.Nombre))
                {
                    var parcial = bll.RegistrarPagoPlanParcial(
                        clienteId,
                        planId,
                        monto,
                        metodo,
                        concepto,
                        ResolveUsuario(usuario));
                    return CommandResult.Ok("Acceso parcial registrado correctamente.", parcial);
                }

                var operacion = bll.PagarMembresiaCompleta(
                    clienteId,
                    planId,
                    monto,
                    fechaVencimiento,
                    metodo,
                    concepto,
                    ResolveUsuario(usuario));
                return CommandResult.Ok("Membresía registrada correctamente.", operacion);
            }
            catch (Exception ex)
            {
                return CommandResult.Fail(ex.Message);
            }
        }

        public static CommandResult RegistrarPlanParcial(
            int clienteId,
            int planId,
            decimal monto,
            string metodo,
            string concepto,
            string? usuario = null,
            int cantidad = 1)
        {
            try
            {
                var operacion = new MembresiaBLL().RegistrarPagoPlanParcial(
                    clienteId,
                    planId,
                    monto,
                    metodo,
                    concepto,
                    ResolveUsuario(usuario),
                    cantidad);
                return CommandResult.Ok("Acceso parcial registrado correctamente.", operacion);
            }
            catch (Exception ex)
            {
                return CommandResult.Fail(ex.Message);
            }
        }

        public static CommandResult VenderMembresiaFinanciada(
            int clienteId,
            int planId,
            decimal pagoInicial,
            string metodo,
            string conceptoPago,
            DateTime? fechaVencimientoDeuda = null,
            string? usuario = null,
            bool omitirNotificacionWhatsApp = false)
        {
            try
            {
                var bll = new MembresiaBLL();
                var operacion = bll.VenderMembresiaFinanciadaConResultado(
                    clienteId,
                    planId,
                    pagoInicial,
                    metodo,
                    conceptoPago,
                    ResolveUsuario(usuario),
                    fechaVencimientoDeuda,
                    omitirNotificacionWhatsApp);
                return CommandResult.Ok("Membresía financiada registrada.", operacion);
            }
            catch (Exception ex)
            {
                return CommandResult.Fail(ex.Message);
            }
        }

        public static CommandResult RenovarMembresia(
            int clienteId,
            int planId,
            decimal precio,
            string? usuario = null)
            => RenovarMembresia(clienteId, planId, precio, concepto: null, usuario, metodoPago: null);

        public static CommandResult RenovarMembresia(
            int clienteId,
            int planId,
            decimal precio,
            string? concepto,
            string? usuario = null,
            string? metodoPago = null)
        {
            try
            {
                var bll = new RenovacionBLL();
                var operacion = bll.RenovarClienteConResultado(
                    clienteId, planId, precio, ResolveUsuario(usuario), concepto, metodoPago);
                return CommandResult.Ok("Renovación registrada correctamente.", operacion);
            }
            catch (Exception ex)
            {
                return CommandResult.Fail(ex.Message);
            }
        }

        /// <summary>
        /// Renovación con pago inicial + saldo a deuda (misma cadena que Pagos financiado).
        /// </summary>
        public static CommandResult RenovarMembresiaFinanciada(
            int clienteId,
            int planId,
            decimal pagoInicial,
            string metodoPago,
            DateTime fechaVencimientoDeuda,
            string? usuario = null)
        {
            try
            {
                var operacion = new RenovacionBLL().RenovarClienteFinanciadoConResultado(
                    clienteId,
                    planId,
                    pagoInicial,
                    metodoPago,
                    ResolveUsuario(usuario),
                    fechaVencimientoDeuda);
                return CommandResult.Ok("Renovación financiada registrada.", operacion);
            }
            catch (Exception ex)
            {
                return CommandResult.Fail(ex.Message);
            }
        }

        public static CommandResult ProgramarMembresia(
            int clienteId,
            int planId,
            decimal monto,
            DateTime fechaInicioProgramada,
            DateTime fechaFinProgramada,
            string? usuario = null,
            string? nota = null)
        {
            try
            {
                var operacion = new ProgramacionBLL().ProgramarMembresia(
                    clienteId,
                    planId,
                    monto,
                    fechaInicioProgramada,
                    fechaFinProgramada,
                    ResolveUsuario(usuario),
                    nota);
                return CommandResult.Ok("Programación registrada correctamente.", operacion);
            }
            catch (Exception ex)
            {
                return CommandResult.Fail(ex.Message);
            }
        }

        private static string ResolveUsuario(string? usuario)
        {
            if (!string.IsNullOrWhiteSpace(usuario))
                return usuario;
            if (!string.IsNullOrWhiteSpace(Sesion.Usuario))
                return Sesion.Usuario;
            return "ADMIN";
        }
    }
}
