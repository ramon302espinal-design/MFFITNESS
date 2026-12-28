using System;
using BLL.Commands;
using DL;

namespace BLL
{
    public sealed class ContactoWebResultado
    {
        public bool Ok { get; set; }
        public bool YaRegistrado { get; set; }
        public string Mensaje { get; set; } = "";
    }

    /// <summary>Guarda en el software el nombre y el teléfono del pago web.</summary>
    public class ContactoWebBLL
    {
        private readonly ClienteDAL dal = new ClienteDAL();

        public ContactoWebResultado Guardar(string nombre, string telefono)
        {
            string tel = (telefono ?? "").Trim();
            string digitos = "";
            foreach (char ch in tel)
            {
                if (char.IsDigit(ch)) digitos += ch;
            }
            if (digitos.Length < 10) throw new Exception("El teléfono del contacto no es válido.");

            if (dal.ObtenerClientePorTelefono(tel) != null)
            {
                return new ContactoWebResultado
                {
                    Ok = true,
                    YaRegistrado = true,
                    Mensaje = "El contacto ya estaba en el software.",
                };
            }

            string name = (nombre ?? "").Trim();
            if (name.Length < 2) throw new Exception("El nombre del contacto es obligatorio.");

            var result = ClienteCommandService.Agregar(
                name,
                DateTime.Today.AddYears(-18),
                "",
                tel);
            if (!result.Success) throw new Exception(result.Message);

            return new ContactoWebResultado
            {
                Ok = true,
                YaRegistrado = false,
                Mensaje = "Contacto guardado en el software.",
            };
        }
    }
}
