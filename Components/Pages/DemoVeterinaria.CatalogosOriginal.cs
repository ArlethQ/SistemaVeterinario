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
}
