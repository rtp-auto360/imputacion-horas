using HorasProyecto.Api.Common;
using HorasProyecto.Api.Data;
using HorasProyecto.Api.Tables;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;

namespace HorasProyecto.Tests;

public class ProyectoCodigoTests
{
    [Theory]
    [InlineData(" p46a ", "P46A")]
    [InlineData("ABC1234567", "ABC1234567")]
    public void Normaliza_a_mayusculas(string entrada, string esperado) =>
        Assert.Equal(esperado, ProyectoCodigo.Normalizar(entrada, TipoProyecto.General));

    [Theory]
    [InlineData("ab-1")]
    [InlineData("ABC12345678")]
    [InlineData("año")]
    public void Rechaza_formato_no_valido(string codigo) =>
        Assert.Throws<ApiException>(() => ProyectoCodigo.Normalizar(codigo, TipoProyecto.Personal));

    [Fact]
    public void Obligatorio_solo_en_generales()
    {
        Assert.Throws<ApiException>(() => ProyectoCodigo.Normalizar("  ", TipoProyecto.General));
        Assert.Null(ProyectoCodigo.Normalizar("  ", TipoProyecto.Personal));
    }
}

public class CalendarioTests
{
    [Theory]
    [InlineData("2026-12-01", "2026-11-30")] // martes -> lunes
    [InlineData("2026-12-06", "2026-11-30")] // domingo -> lunes anterior
    [InlineData("2026-11-30", "2026-11-30")]
    public void Semana_empieza_en_lunes(string fecha, string lunes) =>
        Assert.Equal(DateOnly.Parse(lunes), Calendario.InicioSemana(DateOnly.Parse(fecha)));

    [Theory]
    [InlineData(0.5, true)]
    [InlineData(7.5, true)]
    [InlineData(1.25, false)]
    public void Fracciones_de_media_hora(double horas, bool ok) =>
        Assert.Equal(ok, Calendario.EsMultiploDeMedia(horas));
}

public class TableEngineTests
{
    private sealed record Fila(string Nombre, double Horas, DateOnly Fecha);

    private static readonly TableColumn<Fila>[] Columnas =
    [
        new("nombre", "Nombre", f => f.Nombre),
        new("horas", "Horas", f => f.Horas),
        new("fecha", "Fecha", f => f.Fecha),
    ];

    private static readonly Fila[] Filas =
    [
        new("José Pérez", 7.5, new DateOnly(2026, 11, 30)),
        new("Ana", 10, new DateOnly(2026, 12, 1)),
        new("Óscar", 2, new DateOnly(2026, 1, 15)),
    ];

    private static TableRequest Req(params (string k, string v)[] q) =>
        TableRequest.From(new QueryCollection(q.ToDictionary(x => x.k, x => new StringValues(x.v))));

    [Fact]
    public void Filtro_ignora_tildes_y_mayusculas()
    {
        var r = TableEngine.Filter(Filas, Columnas, Req(("f.nombre", "JOSE"))).ToList();
        Assert.Single(r);
        Assert.Equal("José Pérez", r[0].Nombre);
    }

    [Fact]
    public void Filtro_compara_con_el_texto_mostrado()
    {
        Assert.Single(TableEngine.Filter(Filas, Columnas, Req(("f.horas", "7,5"))));
        Assert.Single(TableEngine.Filter(Filas, Columnas, Req(("f.fecha", "01/12"))));
    }

    [Fact]
    public void Orden_numerico_no_alfabetico()
    {
        var r = TableEngine.Sort(Filas, Columnas, Req(("sort", "horas"), ("dir", "desc"))).Select(f => f.Horas);
        Assert.Equal([10, 7.5, 2], r);
    }

    [Fact]
    public void Orden_de_texto_en_espanol()
    {
        var r = TableEngine.Sort(Filas, Columnas, Req(("sort", "nombre"))).Select(f => f.Nombre);
        Assert.Equal(["Ana", "José Pérez", "Óscar"], r);
    }

    [Fact]
    public void Limite_maximo_de_pagina()
    {
        Assert.Equal(100, Req().Limit);
        Assert.Equal(TableRequest.MaxLimit, Req(("limit", "100000")).Limit);
    }
}
