using MedicaoSollo.Api.Comum;
using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Contratos;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Domain.Usuarios;

namespace MedicaoSollo.Api.Dtos;

/// <summary>Conversões entre entidades do domínio e DTOs do contrato (docs/02).</summary>
public static class Mapeamentos
{
    public static UsuarioDto ParaDto(this Usuario u) =>
        new(u.Id, u.Nome, u.Email, u.Perfil, Papeis.De(u.Perfil), u.Contratos.Select(c => c.ContratoId).ToList(), u.DeveTrocarSenha);

    /// <summary>
    /// ArquivoDto (docs/02 seção 3.5). <paramref name="enviadoPor"/> é o nome de quem enviou;
    /// <paramref name="colaborador"/>, a referência ao colaborador de <c>ColaboradorId</c> (null se não houver).
    /// </summary>
    public static ArquivoDto ParaDto(this ArquivoImportado a, string enviadoPor, ColaboradorRefDto? colaborador) => new(
        a.Id, a.Tipo, a.TipoAnexo, a.NomeOriginal, a.TamanhoBytes, a.Sha256, a.Versao, a.Vigente,
        a.ColaboradorId, a.Data, colaborador, enviadoPor, a.EnviadoEm);

    /// <summary>ColaboradorRefDto (docs/02 seção 3.5-A): CPF sempre mascarado; matrícula atual ou vazia.</summary>
    public static ColaboradorRefDto ParaRef(this Colaborador c) =>
        new(c.Id, c.Nome, Cpf.Mascarar(c.Cpf), c.Matriculas.FirstOrDefault() ?? string.Empty);

    /// <summary>
    /// VinculoLinhaPlanilhaDto (docs/02 seção 3.5-A). <paramref name="colaboradores"/> traz os colaboradores da linha
    /// e das sugestões; sugestão de colaborador que não existe mais é omitida.
    /// </summary>
    /// <param name="observacoes">3c-B: observações para o ofício por número da linha (<c>ObservacoesOficioAsync</c>).</param>
    public static VinculoLinhaPlanilhaDto ParaDto(
        this LancamentoPlanilha l, Dictionary<Guid, ColaboradorRefDto> colaboradores, IReadOnlyDictionary<int, ObservacaoOficioDto> observacoes) => new(
        l.Id, l.LinhaPlanilha, l.NomeNaPlanilha, l.MatriculaNaPlanilha, l.CargoNaPlanilha, l.StatusVinculo,
        l.ColaboradorId is { } id ? colaboradores.GetValueOrDefault(id) : null,
        l.Sugestoes
            .Where(s => colaboradores.ContainsKey(s.ColaboradorId))
            .Select(s =>
            {
                var c = colaboradores[s.ColaboradorId];
                return new SugestaoColaboradorDto(c.Id, c.Nome, c.CpfMascarado, c.Matricula, s.Similaridade);
            })
            .ToList(),
        observacoes.GetValueOrDefault(l.LinhaPlanilha));

    /// <summary>
    /// ResultadoProcessamentoDto (docs/02 seção 3.6). <paramref name="executadoPor"/> é o nome do usuário.
    /// Pendências zeradas até a etapa 3 (passos 4 a 8 do processamento).
    /// </summary>
    public static ResultadoProcessamentoDto ParaDto(this Processamento p, string executadoPor) => new(
        p.Id, p.ExecutadoEm, executadoPor, p.DuracaoMs, p.Sucesso,
        p.ErrosLayout.Select(e => e.ParaDto()).ToList(),
        p.Avisos.Select(e => e.ParaDto()).ToList(),
        new ContagensProcessamentoDto(
            p.Contagens.ColaboradoresPlanilha, p.Contagens.CartoesLidos, p.Contagens.DiasLidos,
            p.Contagens.Ocorrencias, p.Contagens.Coberturas, p.Contagens.AnexosVinculados, p.Contagens.AnexosSemVinculo,
            p.Contagens.PaginasPdf, p.Contagens.LinhasPlanilhaConfirmadas, p.Contagens.LinhasPlanilhaPendentes,
            p.Contagens.PaginasAnexasConfirmadas, p.Contagens.PaginasAnexasPendentes, p.Contagens.CartoesSemAssinatura),
        new PendenciasProcessamentoDto(
            p.Contagens.Pendencias.Novas, p.Contagens.Pendencias.Mantidas, p.Contagens.Pendencias.ResolvidasPorReprocessamento,
            new Dictionary<RegraId, int>(p.Contagens.Pendencias.PorRegra)));

    public static ErroImportacaoDto ParaDto(this ErroImportacao e) => new(e.Arquivo, e.Local, e.Codigo, e.Mensagem);

    /// <summary>
    /// PaginaAnexaDto (docs/02 seção 3.5-A). <paramref name="datas"/> (v0.8): os dias que a página comprova, de
    /// <c>SituacaoDocumentos.DatasComprovadas</c> (vazio para quem não é confirmada).
    /// </summary>
    public static PaginaAnexaDto ParaDto(
        this PaginaAnexa p, Dictionary<Guid, ColaboradorRefDto> colaboradores, IReadOnlyDictionary<Guid, IReadOnlyList<DateOnly>> datas) => new(
        p.Id, p.ArquivoId, p.PaginaInicial, p.PaginaFinal, p.Status,
        colaboradores.Ref(p.ColaboradorSugeridoId), p.OrigemSugestao,
        colaboradores.Ref(p.ColaboradorId), p.TipoAnexo,
        datas.GetValueOrDefault(p.Id) ?? Array.Empty<DateOnly>(),
        p.DatasLidas);

    /// <param name="perfil">Perfil do usuário do token: define <c>acoesPermitidas</c>.</param>
    public static ContratoDto ParaDto(this Contrato c, Perfil perfil) =>
        new(c.Id, c.Numero, c.Contratante, c.Contratada, c.CnpjContratada, c.Objeto, c.VigenciaInicio, c.VigenciaFim,
            AcaoContratoExtensions.AcoesPermitidas(perfil, c.Parametros.SolloOperaEnvio));

    public static ParametrosDto ParaDto(this ParametrosContrato p) => new(
        p.DivisorHoraDia,
        new PercentuaisProvisaoDto(p.Percentuais.DecimoTerceiro, p.Percentuais.Ferias, p.Percentuais.FgtsRescisao, p.Percentuais.GrupoA),
        p.ImrFaixas.OrderBy(f => f.De).Select(f => new FaixaImrDto(f.De, f.Ate, f.DescontoPercentual)).ToList(),
        new Dictionary<IndicadorImr, int>(p.ImrPontos),
        p.ToleranciaSaldoHorasMinutos,
        p.ToleranciaChegadaCoberturaMinutos,
        p.CargosSemCoberturaFerias.ToList(),
        p.DescontoVaFalta,
        p.MeioPeriodoSemBatidaEhAusencia,
        p.DiasLicencaRegistro,
        p.ImrSobreFaturaPosGlosa,
        p.FeriasIsentasGeramGlosa,
        p.FeriadosExtras.Order().ToList(),
        p.ToleranciaValoresReais,
        p.VigenciaGlosaDispensa,
        p.RestringirValoresSollo,
        p.SolloOperaEnvio,
        p.LimiteJornadaContinuaMinutos,
        p.ToleranciaJornadaContinuaMinutos);

    public static ParametrosContrato ParaDominio(this ParametrosDto d) => new()
    {
        DivisorHoraDia = d.DivisorHoraDia,
        Percentuais = d.Percentuais is null
            ? null!
            : new PercentuaisProvisao
            {
                DecimoTerceiro = d.Percentuais.DecimoTerceiro,
                Ferias = d.Percentuais.Ferias,
                FgtsRescisao = d.Percentuais.FgtsRescisao,
                GrupoA = d.Percentuais.GrupoA,
            },
        ImrFaixas = (d.ImrFaixas ?? [])
            .Select(f => new FaixaImr { De = f.De, Ate = f.Ate, DescontoPercentual = f.DescontoPercentual })
            .ToList(),
        ImrPontos = d.ImrPontos is null ? new() : new Dictionary<IndicadorImr, int>(d.ImrPontos),
        ToleranciaSaldoHorasMinutos = d.ToleranciaSaldoHorasMinutos,
        ToleranciaChegadaCoberturaMinutos = d.ToleranciaChegadaCoberturaMinutos,
        CargosSemCoberturaFerias = (d.CargosSemCoberturaFerias ?? []).Distinct().ToList(),
        DescontoVaFalta = d.DescontoVaFalta,
        MeioPeriodoSemBatidaEhAusencia = d.MeioPeriodoSemBatidaEhAusencia,
        DiasLicencaRegistro = d.DiasLicencaRegistro,
        ImrSobreFaturaPosGlosa = d.ImrSobreFaturaPosGlosa,
        FeriasIsentasGeramGlosa = d.FeriasIsentasGeramGlosa,
        FeriadosExtras = d.FeriadosExtras?.ToList()!,
        ToleranciaValoresReais = d.ToleranciaValoresReais,
        VigenciaGlosaDispensa = d.VigenciaGlosaDispensa ?? string.Empty,
        RestringirValoresSollo = d.RestringirValoresSollo,
        SolloOperaEnvio = d.SolloOperaEnvio,
        LimiteJornadaContinuaMinutos = d.LimiteJornadaContinuaMinutos,
        ToleranciaJornadaContinuaMinutos = d.ToleranciaJornadaContinuaMinutos,
    };

    /// <param name="dataReferencia">Data para escolher o valor vigente (normalmente hoje).</param>
    public static CargoDto ParaDto(this Cargo c, DateOnly dataReferencia)
    {
        // Vigente na data; se nenhuma cobrir a data (ex.: vigência futura), mostra a mais recente.
        var valor = c.ValorVigenteEm(dataReferencia) ?? c.Valores.MaxBy(v => v.VigenciaInicio);
        return new CargoDto(
            c.Id,
            c.Nome,
            c.Aliases.ToList(),
            valor is null
                ? null
                : new ValorVigenteDto(valor.ValorPosto, valor.Remuneracao, valor.VaDia, valor.VigenciaInicio, valor.VigenciaFim),
            c.Requisitos.ParaDto());
    }

    public static RequisitosCargoDto ParaDto(this RequisitosCargo r) => new(
        r.Escolaridade,
        r.ExigeRegistroProfissional,
        r.ExigeIdiomaAvancado,
        r.ExperienciaMesesMin,
        r.ExperienciaAdmPublicaMesesMin,
        r.Cursos.ToList());

    public static RequisitosCargo ParaDominio(this RequisitosCargoDto d) => new()
    {
        Escolaridade = d.Escolaridade,
        ExigeRegistroProfissional = d.ExigeRegistroProfissional,
        ExigeIdiomaAvancado = d.ExigeIdiomaAvancado,
        ExperienciaMesesMin = d.ExperienciaMesesMin,
        ExperienciaAdmPublicaMesesMin = d.ExperienciaAdmPublicaMesesMin,
        Cursos = (d.Cursos ?? []).ToList(),
    };

    /// <summary>D35 (docs/04): ColaboradorDto das rotas novas.</summary>
    public static ColaboradorAtivoDto ParaAtivoDto(this Colaborador c, IReadOnlyDictionary<Guid, Cargo> cargos, DateOnly hoje) => new(
        c.Id,
        c.Nome,
        Cpf.Mascarar(c.Cpf),
        c.Matriculas.FirstOrDefault(),
        c.CargoAtualId is { } id && cargos.TryGetValue(id, out var cargo) ? new CargoResumoDto(cargo.Id, cargo.Nome) : null,
        c.Admissao,
        c.Demissao,
        BuscaColaboradores.Ativo(c, hoje),
        c.OptanteVt,
        c.VtGo);

    public static ColaboradorDto ParaDto(this Colaborador c, Cargo? cargoAtual) => new(
        c.Id,
        Cpf.Mascarar(c.Cpf),
        c.Nome,
        c.Matriculas.ToList(),
        cargoAtual is null ? null : new CargoResumoDto(cargoAtual.Id, cargoAtual.Nome),
        c.Admissao,
        c.Demissao,
        c.Qualificacoes.ParaDto());

    public static QualificacoesDto ParaDto(this QualificacoesColaborador q) => new(
        q.Escolaridade,
        q.RegistroProfissional,
        q.IdiomaAvancado,
        q.ExperienciaMeses,
        q.ExperienciaAdmPublicaMeses,
        q.ComprovanteArquivoIds.ToList());

    public static QualificacoesColaborador ParaDominio(this QualificacoesDto d) => new()
    {
        Escolaridade = d.Escolaridade,
        RegistroProfissional = d.RegistroProfissional,
        IdiomaAvancado = d.IdiomaAvancado,
        ExperienciaMeses = d.ExperienciaMeses,
        ExperienciaAdmPublicaMeses = d.ExperienciaAdmPublicaMeses,
        ComprovanteArquivoIds = (d.ComprovanteArquivoIds ?? []).ToList(),
    };
}
