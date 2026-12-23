using HosvetKardex.Web.Models;
namespace HosvetKardex.Web.Components.Pages;
public partial class DemoVeterinaria
{
    private string CatalogoTipoDemo="",GrupoCatalogoDemo="",TipoClinicoOriginalDemo="Especie";
    private Registro? EditorCatalogoOriginalDemo,EditorClinicoDemo;
    private Producto? EditorProductoOriginalDemo;
    private string TipoCatalogoActualDemo=>CatalogoTipoDemo==""?Vista:CatalogoTipoDemo;
    private (string Id,string Nombre)[] OpcionesCatalogoOriginalDemo=>Vista switch
    {
        "productos"=>[("productos","Productos e insumos"),("grupos-productos","Categorías de productos"),("subgrupos-productos","Subcategorías de productos")],
        "servicios"=>VistaPermitidaDemo("hospital")?[("servicios","Servicios"),("consultas","Precios de consulta (Default)"),("hospitalizacion","Hospitalización y recuperación (Default)"),("grupos-servicios","Categorías de servicios"),("subgrupos-servicios","Subcategorías de servicios")]:[("servicios","Servicios"),("consultas","Precios de consulta (Default)"),("grupos-servicios","Categorías de servicios"),("subgrupos-servicios","Subcategorías de servicios")],
        _=>[("diagnosticos","Diagnósticos"),("grupos-diagnosticos","Grupos diagnósticos")]
    };
    private IEnumerable<string> GruposCatalogoOriginalDemo=> (Vista switch{"productos"=>Productos.Select(p=>p.Categoria),"servicios"=>Registros("servicios").Select(r=>r.Responsable),_=>Registros("diagnosticos").Select(r=>r.Categoria)}).Where(x=>!string.IsNullOrWhiteSpace(x)).Distinct().OrderBy(x=>x);
    private void CambiarTipoCatalogoDemo(string tipo){if(!OpcionesCatalogoOriginalDemo.Any(o=>o.Id==tipo))return;CatalogoTipoDemo=tipo;EditorCatalogoOriginalDemo=null;EditorProductoOriginalDemo=null;LimpiarCatalogoOriginalDemo();}
    private void LimpiarCatalogoOriginalDemo(){Filtro=EstadoFiltro=GrupoCatalogoDemo="";}
    private List<Registro> ListaCatalogoOriginalDemo=>Registros(TipoCatalogoActualDemo switch{"diagnosticos"=>"diagnosticos","servicios" or "consultas" or "hospitalizacion"=>"servicios",_=>"catalogos"});
    private IEnumerable<Registro> FiltrarCatalogoOriginalDemo()
    {
        var tipo=TipoCatalogoActualDemo;
        return ListaCatalogoOriginalDemo.Where(r=>(tipo switch{"diagnosticos"=>true,"servicios"=>true,"consultas"=>r.Responsable=="Consulta","hospitalizacion"=>r.Responsable=="Hospitalización",_=>r.Categoria=="operativo:"+tipo})&&Coincide(r.Detalle+" "+r.Responsable+" "+r.Categoria,Filtro)&&(EstadoFiltro==""||r.Estado==EstadoFiltro)&&(GrupoCatalogoDemo==""||(tipo=="diagnosticos"?r.Categoria:r.Responsable)==GrupoCatalogoDemo));
    }
    private void AbrirCatalogoOriginalDemo(Registro? r=null){if(!PuedeAccederDemo(Vista))return;if(TipoCatalogoActualDemo=="productos"){EditarProductoOriginalDemo();return;}EditorCatalogoOriginalDemo=r is null?new(){Estado="Activo",Categoria=TipoCatalogoActualDemo=="diagnosticos"?"General":"operativo:"+TipoCatalogoActualDemo,Responsable=TipoCatalogoActualDemo switch{"consultas"=>"Consulta","hospitalizacion"=>"Hospitalización","servicios"=>"Consulta",_=>""}}:r with{};Error="";}
    private void GuardarCatalogoOriginalDemo(){if(!PuedeAccederDemo(Vista)||EditorCatalogoOriginalDemo is not { } r)return;if(string.IsNullOrWhiteSpace(r.Detalle)||string.IsNullOrWhiteSpace(r.Responsable)&&TipoCatalogoActualDemo=="diagnosticos"||r.Valor<0){Error="Completa descripción, código y precio válido.";return;}var lista=ListaCatalogoOriginalDemo;var idx=lista.FindIndex(x=>x.Id==r.Id);if(idx>=0)lista[idx]=r;else{r.Id=Siguiente(lista.Select(x=>x.Id));lista.Add(r);}EditorCatalogoOriginalDemo=null;Registrar("Catálogo guardado: "+r.Detalle);Aviso("Registro guardado.");}
    private void AlternarRegistroCatalogoOriginalDemo(Registro r){if(!PuedeAccederDemo(Vista))return;r.Estado=r.Estado=="Activo"?"Inactivo":"Activo";Registrar("Estado de catálogo modificado: "+r.Detalle);}
    private void EditarProductoOriginalDemo(Producto? p=null){if(!PuedeAccederDemo("productos"))return;EditorProductoOriginalDemo=p is null?new():new(){Id=p.Id,Nombre=p.Nombre,Stock=p.Stock,Precio=p.Precio,Categoria=p.Categoria,Codigo=p.Codigo,Subcategoria=p.Subcategoria,Presentacion=p.Presentacion,Estado=p.Estado};Error="";}
    private void GuardarProductoOriginalDemo(){if(!PuedeAccederDemo("productos")||EditorProductoOriginalDemo is not { } p)return;if(string.IsNullOrWhiteSpace(p.Nombre)||string.IsNullOrWhiteSpace(p.Categoria)||p.Precio<0||Productos.Any(x=>x.Id!=p.Id&&(x.Nombre.Equals(p.Nombre,StringComparison.OrdinalIgnoreCase)||!string.IsNullOrWhiteSpace(p.Codigo)&&x.Codigo.Equals(p.Codigo,StringComparison.OrdinalIgnoreCase)))){Error="Completa los datos y verifica que el registro sea único.";return;}var idx=Productos.FindIndex(x=>x.Id==p.Id);if(idx<0){p.Id=Siguiente(Productos.Select(x=>x.Id));Productos.Add(p);}else Productos[idx]=p;EditorProductoOriginalDemo=null;Registrar("Producto guardado: "+p.Nombre);Aviso("Producto actualizado.");}
    private void AlternarProductoOriginalDemo(Producto p){if(!PuedeAccederDemo("productos"))return;p.Estado=p.Estado=="Activo"?"Inactivo":"Activo";Registrar("Estado de producto modificado: "+p.Nombre);}
    private static readonly string[] TiposClinicosDemo=["Especie","Raza","Especialidad","Clase de fauna y animales exóticos","Categoría de ingreso","Tipo de sangre"];
    private IEnumerable<string> EspeciesDemo=>Registros("catalogos").Where(r=>r.Responsable=="Especie"&&r.Estado=="Activo").Select(r=>r.Detalle);
    private IEnumerable<Registro> ClinicosFiltradosDemo=>Registros("catalogos").Where(r=>r.Responsable==TipoClinicoOriginalDemo&&!r.Categoria.StartsWith("operativo:"));
    private void EditarClinicoDemo(Registro? r=null){if(!PuedeAccederDemo("catalogos"))return;EditorClinicoDemo=r is null?new(){Estado="Activo",Responsable=TipoClinicoOriginalDemo}:r with{};Error="";}
    private void GuardarClinicoDemo(){if(!PuedeAccederDemo("catalogos")||EditorClinicoDemo is not { } r)return;if(string.IsNullOrWhiteSpace(r.Detalle)||TipoClinicoOriginalDemo=="Raza"&&string.IsNullOrWhiteSpace(r.Notas)){Error="Completa los datos requeridos.";return;}var lista=Registros("catalogos");if(lista.Any(x=>x.Id!=r.Id&&x.Responsable==r.Responsable&&x.Detalle.Equals(r.Detalle,StringComparison.OrdinalIgnoreCase))){Error="Ya existe este registro.";return;}var idx=lista.FindIndex(x=>x.Id==r.Id);if(idx>=0)lista[idx]=r;else{r.Id=Siguiente(lista.Select(x=>x.Id));lista.Add(r);}EditorClinicoDemo=null;Registrar("Catálogo clínico guardado: "+r.Detalle);Aviso("Registro guardado.");}
    private void EliminarClinicoDemo(Registro r){if(!PuedeAccederDemo("catalogos"))return;if(r.Responsable=="Especie"&&Pacientes.Any(p=>p.Especie==r.Detalle)||r.Responsable=="Raza"&&Pacientes.Any(p=>p.Raza==r.Detalle)){Error="No se puede eliminar un catálogo utilizado por un paciente.";return;}Registros("catalogos").RemoveAll(x=>x.Id==r.Id);EditorClinicoDemo=null;Registrar("Catálogo clínico eliminado: "+r.Detalle);Aviso("Registro eliminado.");}
    private static readonly Dictionary<string,string> ClavesCatalogosDemo=new(StringComparer.OrdinalIgnoreCase)
    {
        ["especies"]="Especie",["razas"]="Raza",["especialidades"]="Especialidad",
        ["clases"]="Clase de fauna y animales exóticos",["categorias-ingreso"]="Categoría de ingreso",["tipos-sangre"]="Tipo de sangre"
    };
    private static readonly TipoCatalogoAdministrativo[] TiposCatalogosCompartidosDemo=[
        new("especies","Especies"),new("razas","Razas",true),new("especialidades","Especialidades"),
        new("clases","Clases de fauna y animales exóticos"),new("categorias-ingreso","Categorías de ingreso"),new("tipos-sangre","Tipos de sangre")];
    private List<CatalogoAdministrativoDto> ConsultarCatalogosCompartidosDemo(string tipo)
    {
        if(!ClavesCatalogosDemo.TryGetValue(tipo,out var clave))return [];
        var lista=Registros("catalogos");
        return lista.Where(r=>r.Responsable==clave&&!r.Categoria.StartsWith("operativo:")).Select(r=>new CatalogoAdministrativoDto
        {
            Id=r.Id,Descripcion=r.Detalle,Estado=r.Estado=="Activo"?"A":"I",
            IdPadre=tipo=="razas"?lista.FirstOrDefault(e=>e.Responsable=="Especie"&&e.Detalle==r.Notas)?.Id:null,
            PadreDescripcion=tipo=="razas"?r.Notas:""
        }).OrderBy(r=>r.Descripcion).ToList();
    }
    private (bool Exito,string Mensaje) GuardarCatalogosCompartidosDemo(string tipo,CatalogoAdministrativoDto dto)
    {
        if(!VistaPermitidaDemo("catalogos")||!ClavesCatalogosDemo.TryGetValue(tipo,out var clave))return(false,"Vista no disponible.");
        var texto=dto.Descripcion.Trim();var lista=Registros("catalogos");
        var padre=tipo=="razas"?lista.FirstOrDefault(x=>x.Id==dto.IdPadre&&x.Responsable=="Especie"&&x.Estado=="Activo"):null;
        if(texto.Length is <1 or >150 || tipo=="razas"&&padre is null)return(false,"Completa los datos requeridos.");
        if(lista.Any(x=>x.Id!=dto.Id&&x.Responsable==clave&&x.Detalle.Equals(texto,StringComparison.OrdinalIgnoreCase)))return(false,"Ya existe ese registro.");
        var r=lista.FirstOrDefault(x=>x.Id==dto.Id&&x.Responsable==clave&&!x.Categoria.StartsWith("operativo:"));
        if(dto.Id>0&&r is null)return(false,"Registro no encontrado.");
        if(r is null){r=new(){Id=Siguiente(lista.Select(x=>x.Id)),Responsable=clave};lista.Add(r);}
        var anterior=r.Detalle;r.Detalle=texto;r.Estado=dto.Estado=="A"?"Activo":"Inactivo";r.Notas=padre?.Detalle??"";
        if(tipo=="especies"&&anterior!=texto){foreach(var raza in lista.Where(x=>x.Responsable=="Raza"&&x.Notas==anterior))raza.Notas=texto;foreach(var pet in Pacientes.Where(x=>x.Especie==anterior))pet.Especie=texto;}
        if(tipo=="razas"&&anterior!=texto){foreach(var pet in Pacientes.Where(x=>x.Raza==anterior))pet.Raza=texto;}
        Registrar("Catálogo clínico guardado: "+texto);return(true,"Registro guardado.");
    }
    private (bool Exito,string Mensaje) EliminarCatalogosCompartidosDemo(string tipo,int id)
    {
        if(!VistaPermitidaDemo("catalogos")||!ClavesCatalogosDemo.TryGetValue(tipo,out var clave))return(false,"Vista no disponible.");
        var lista=Registros("catalogos");var r=lista.FirstOrDefault(x=>x.Id==id&&x.Responsable==clave&&!x.Categoria.StartsWith("operativo:"));
        if(r is null)return(false,"Registro no encontrado.");
        if(tipo=="especies"&&(Pacientes.Any(p=>p.Especie==r.Detalle)||lista.Any(x=>x.Responsable=="Raza"&&x.Notas==r.Detalle))||tipo=="razas"&&Pacientes.Any(p=>p.Raza==r.Detalle))return(false,"El registro está relacionado con otros datos de prueba.");
        lista.Remove(r);Registrar("Catálogo clínico eliminado: "+r.Detalle);return(true,"Registro eliminado.");
    }
}
