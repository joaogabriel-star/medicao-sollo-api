// Escrita à mão (etapa 3c, passo 1): só as duas colunas novas da pendência, sem cópia do modelo inteiro.
// O modelo completo continua no MedicaoSolloDbContextModelSnapshot, que recebeu as mesmas colunas.
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedicaoSollo.Infrastructure.Persistencia.Migrations
{
    [DbContext(typeof(MedicaoSolloDbContext))]
    [Migration("20261208170000_AdicionaNaturezaEvidenciasPendencia")]
    partial class AdicionaNaturezaEvidenciasPendencia
    {
    }
}
