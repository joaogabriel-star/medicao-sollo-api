using MedicaoSollo.Domain.Auditoria;
using MedicaoSollo.Domain.Ausencias;
using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Competencias;
using MedicaoSollo.Domain.Contratos;
using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Domain.Medicao;
using MedicaoSollo.Domain.Pendencias;
using MedicaoSollo.Domain.PontoExcel;
using MedicaoSollo.Domain.Usuarios;
using MedicaoSollo.Infrastructure.Ambientes;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Infrastructure.Persistencia;

public sealed class MedicaoSolloDbContext(DbContextOptions<MedicaoSolloDbContext> options) : DbContext(options)
{
    public DbSet<Contrato> Contratos => Set<Contrato>();
    public DbSet<Cargo> Cargos => Set<Cargo>();
    public DbSet<ValorCargo> ValoresCargo => Set<ValorCargo>();
    public DbSet<Colaborador> Colaboradores => Set<Colaborador>();
    public DbSet<Competencia> Competencias => Set<Competencia>();
    public DbSet<HistoricoStatusCompetencia> HistoricosStatusCompetencia => Set<HistoricoStatusCompetencia>();
    public DbSet<ArquivoImportado> ArquivosImportados => Set<ArquivoImportado>();
    public DbSet<CartaoPonto> CartoesPonto => Set<CartaoPonto>();
    public DbSet<DiaPonto> DiasPonto => Set<DiaPonto>();
    public DbSet<LancamentoPlanilha> LancamentosPlanilha => Set<LancamentoPlanilha>();
    public DbSet<PaginaAnexa> PaginasAnexas => Set<PaginaAnexa>();
    public DbSet<DecisaoPaginaAnexa> DecisoesPaginasAnexas => Set<DecisaoPaginaAnexa>();
    public DbSet<Processamento> Processamentos => Set<Processamento>();
    public DbSet<LinhaMedicao> LinhasMedicao => Set<LinhaMedicao>();
    public DbSet<Ocorrencia> Ocorrencias => Set<Ocorrencia>();
    public DbSet<Cobertura> Coberturas => Set<Cobertura>();
    public DbSet<AusenciaDia> AusenciasDia => Set<AusenciaDia>();
    public DbSet<Pendencia> Pendencias => Set<Pendencia>();
    public DbSet<PendenciaInteracao> PendenciaInteracoes => Set<PendenciaInteracao>();
    public DbSet<AjusteManual> AjustesManuais => Set<AjusteManual>();
    public DbSet<ItemImr> ItensImr => Set<ItemImr>();
    public DbSet<Usuario> Usuarios => Set<Usuario>();
    public DbSet<UsuarioContrato> UsuariosContratos => Set<UsuarioContrato>();
    public DbSet<LogAcesso> LogsAcesso => Set<LogAcesso>();
    public DbSet<MarcadorAmbiente> MarcadoresAmbiente => Set<MarcadorAmbiente>();
    public DbSet<RegistroAusencia> RegistrosAusencia => Set<RegistroAusencia>();
    public DbSet<ImportacaoPonto> ImportacoesPonto => Set<ImportacaoPonto>();
    public DbSet<DiaPontoExcel> DiasPontoExcel => Set<DiaPontoExcel>();
    public DbSet<TraducaoOcorrenciaPonto> TraducoesOcorrenciaPonto => Set<TraducaoOcorrenciaPonto>();
    public DbSet<DecisaoConferencia> DecisoesConferencia => Set<DecisaoConferencia>();
    public DbSet<ParametrosMedicaoMes> ParametrosMedicaoMes => Set<ParametrosMedicaoMes>();
    public DbSet<GeracaoMedicao> GeracoesMedicao => Set<GeracaoMedicao>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(MedicaoSolloDbContext).Assembly);

        // Por último, porque precisa enxergar o modelo completo:
        // Ids, decimal(18,2) padrão, enums como texto e snake_case.
        modelBuilder.AplicarConvencoesDoProjeto();
    }
}
