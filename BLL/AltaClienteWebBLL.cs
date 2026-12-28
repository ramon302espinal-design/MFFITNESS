using System;
using BLL.Commands;
using DL;
using DTO;

namespace BLL
{
    public sealed class AltaClienteWebSolicitud
    {
        public string Nombre { get; set; } = "";
        public string FechaNacimiento { get; set; } = "";
        public string Telefono { get; set; } = "";
        public string Cedula { get; set; } = "";
        public string Direccion { get; set; } = "";
        public string FechaIngreso { get; set; } = "";
        public string Sexo { get; set; } = "";
        public string EmergenciaNombre { get; set; } = "";
        public string EmergenciaParentesco { get; set; } = "";
        public string EmergenciaTelefono { get; set; } = "";
        public string EmergenciaTelefonoAlt { get; set; } = "";
        public bool Diabetes { get; set; }
        public bool Hipertension { get; set; }
        public bool Asma { get; set; }
        public bool ProblemasCardiacos { get; set; }
        public bool ColesterolAlto { get; set; }
        public bool Artritis { get; set; }
        public bool Hernia { get; set; }
        public bool Epilepsia { get; set; }
        public bool Embarazo { get; set; }
        public bool NingunaEnfermedad { get; set; }
        public string EnfermedadOtra { get; set; } = "";
        public bool LesionHombro { get; set; }
        public bool LesionRodilla { get; set; }
        public bool LesionEspalda { get; set; }
        public bool LesionCuello { get; set; }
        public bool LesionTobillo { get; set; }
        public bool LesionCadera { get; set; }
        public bool LesionOtro { get; set; }
        public bool NingunaLesion { get; set; }
        public string LesionDescripcion { get; set; } = "";
        public bool TomaMedicamentos { get; set; }
        public string ListaMedicamentos { get; set; } = "";
        public bool TieneAlergias { get; set; }
        public string AlergiasDescripcion { get; set; } = "";
        public bool TieneCirugias { get; set; }
        public string CirugiasDescripcion { get; set; } = "";
        public string CirugiasFecha { get; set; } = "";
        public bool ObjPerderGrasa { get; set; }
        public bool ObjGanarMasa { get; set; }
        public bool ObjTonificar { get; set; }
        public bool ObjMejorarCondicion { get; set; }
        public bool ObjRehabilitacion { get; set; }
        public bool ObjSalud { get; set; }
        public bool ObjCompetencia { get; set; }
        public bool ObjOtro { get; set; }
        public string ObjOtroDescripcion { get; set; } = "";
        public string ExperienciaNivel { get; set; } = "";
        public string ExperienciaOtraDetalle { get; set; } = "";
        public string HorarioPreferido { get; set; } = "";
        public string HorarioVariadoDetalle { get; set; } = "";
    }

    public sealed class AltaClienteWebResultado
    {
        public bool Ok { get; set; }
        public bool YaRegistrado { get; set; }
        public string Mensaje { get; set; } = "";
    }

    /// <summary>
    /// Guarda en el POS la ficha que el cliente llenó en la web al elegir un plan.
    /// Si el teléfono ya existe, no crea otro cliente.
    /// </summary>
    public class AltaClienteWebBLL
    {
        private readonly ClienteDAL clienteDal = new ClienteDAL();

        public AltaClienteWebResultado Guardar(AltaClienteWebSolicitud solicitud)
        {
            if (solicitud == null) throw new Exception("Falta la ficha del cliente.");

            string telefono = (solicitud.Telefono ?? "").Trim();
            string digitos = "";
            foreach (char ch in telefono)
            {
                if (char.IsDigit(ch)) digitos += ch;
            }
            if (digitos.Length < 10) throw new Exception("El teléfono del cliente es obligatorio.");

            if (clienteDal.ObtenerClientePorTelefono(telefono) != null)
            {
                return new AltaClienteWebResultado
                {
                    Ok = true,
                    YaRegistrado = true,
                    Mensaje = "Este teléfono ya está registrado en el software.",
                };
            }

            string nombre = (solicitud.Nombre ?? "").Trim();
            if (nombre.Length == 0) throw new Exception("El nombre es obligatorio.");

            if (!DateTime.TryParse(solicitud.FechaNacimiento, out DateTime nacimiento))
                throw new Exception("La fecha de nacimiento no es válida.");
            if (nacimiento.Date > DateTime.Today)
                throw new Exception("La fecha de nacimiento no puede ser futura.");

            string sexo = (solicitud.Sexo ?? "").Trim();
            if (sexo is not ("Masculino" or "Femenino" or "Otro"))
                throw new Exception("Seleccione el sexo del cliente.");

            DateTime ingreso = DateTime.Today;
            if (!string.IsNullOrWhiteSpace(solicitud.FechaIngreso)
                && DateTime.TryParse(solicitud.FechaIngreso, out DateTime ingresoLeido))
            {
                ingreso = ingresoLeido.Date;
            }

            var ficha = new ClienteFichaSaludDTO
            {
                EmergenciaNombre = solicitud.EmergenciaNombre,
                EmergenciaParentesco = solicitud.EmergenciaParentesco,
                EmergenciaTelefono = solicitud.EmergenciaTelefono,
                EmergenciaTelefonoAlt = solicitud.EmergenciaTelefonoAlt,
                Diabetes = solicitud.Diabetes,
                Hipertension = solicitud.Hipertension,
                Asma = solicitud.Asma,
                ProblemasCardiacos = solicitud.ProblemasCardiacos,
                ColesterolAlto = solicitud.ColesterolAlto,
                Artritis = solicitud.Artritis,
                Hernia = solicitud.Hernia,
                Epilepsia = solicitud.Epilepsia,
                Embarazo = solicitud.Embarazo,
                NingunaEnfermedad = solicitud.NingunaEnfermedad,
                EnfermedadOtra = solicitud.EnfermedadOtra,
                LesionHombro = solicitud.LesionHombro,
                LesionRodilla = solicitud.LesionRodilla,
                LesionEspalda = solicitud.LesionEspalda,
                LesionCuello = solicitud.LesionCuello,
                LesionTobillo = solicitud.LesionTobillo,
                LesionCadera = solicitud.LesionCadera,
                LesionOtro = solicitud.LesionOtro,
                NingunaLesion = solicitud.NingunaLesion,
                LesionDescripcion = solicitud.LesionDescripcion,
                TomaMedicamentos = solicitud.TomaMedicamentos,
                ListaMedicamentos = solicitud.ListaMedicamentos,
                TieneAlergias = solicitud.TieneAlergias,
                AlergiasDescripcion = solicitud.AlergiasDescripcion,
                TieneCirugias = solicitud.TieneCirugias,
                CirugiasDescripcion = solicitud.CirugiasDescripcion,
                ObjPerderGrasa = solicitud.ObjPerderGrasa,
                ObjGanarMasa = solicitud.ObjGanarMasa,
                ObjTonificar = solicitud.ObjTonificar,
                ObjMejorarCondicion = solicitud.ObjMejorarCondicion,
                ObjRehabilitacion = solicitud.ObjRehabilitacion,
                ObjSalud = solicitud.ObjSalud,
                ObjCompetencia = solicitud.ObjCompetencia,
                ObjOtro = solicitud.ObjOtro,
                ObjOtroDescripcion = solicitud.ObjOtroDescripcion,
                ExperienciaNivel = solicitud.ExperienciaNivel,
                ExperienciaOtraDetalle = solicitud.ExperienciaOtraDetalle,
                HorarioPreferido = solicitud.HorarioPreferido,
                HorarioVariadoDetalle = solicitud.HorarioVariadoDetalle,
                FechaIngreso = ingreso,
            };

            if (solicitud.TieneCirugias)
            {
                if (!DateTime.TryParse(solicitud.CirugiasFecha, out DateTime cirugia))
                    throw new Exception("Cirugías: indique la fecha.");
                ficha.CirugiasFecha = cirugia.Date;
            }

            if (!ClienteFichaSaludValidator.Validar(ficha, out string errorFicha))
                throw new Exception(errorFicha);

            var result = ClienteCommandService.AgregarConFicha(
                nombre,
                nacimiento.Date,
                (solicitud.Direccion ?? "").Trim(),
                telefono,
                sexo,
                ficha,
                string.IsNullOrWhiteSpace(solicitud.Cedula) ? null : solicitud.Cedula.Trim());

            if (!result.Success) throw new Exception(result.Message);

            return new AltaClienteWebResultado
            {
                Ok = true,
                YaRegistrado = false,
                Mensaje = "Cliente guardado en el software.",
            };
        }
    }
}
