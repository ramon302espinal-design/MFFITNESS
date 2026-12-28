using BLL;

namespace BLL.Tests;

public class PagoWebCalificacionTests
{
    [Theory]
    [InlineData(1, "Calificación: Nivel 1 · Principiante. Preparación física.")]
    [InlineData(2, "Calificación: Nivel 2 · Intermedio. Evaluación de capacidad.")]
    [InlineData(3, "Calificación: Nivel 3 · Avanzado. Posible ingreso al programa.")]
    public void TextoCalificacion_nombra_el_nivel(int nivel, string esperado)
    {
        Assert.Equal(esperado, PagoWebBLL.TextoCalificacion(nivel));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(4)]
    public void TextoCalificacion_ignora_un_nivel_invalido(int? nivel)
    {
        Assert.Equal("", PagoWebBLL.TextoCalificacion(nivel));
    }
}
