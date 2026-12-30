# Numi — mascota de e-ForVets

El personaje se reconstruyó a partir de la fotografía suministrada, no de un modelo original. 
Su versión inicial es una aproximación estilizada con piezas rígidas articuladas.

## Modelo editable
- `wwwroot/models/numi/numi.glb`: modelo glTF 2.0 con materiales y diez clips.
- `node scripts/numi/build-model.mjs`: regenera el archivo desde el código de geometría.
- `node scripts/numi/test-model.mjs`: verifica el contenedor, mallas, índices y animaciones.
- Blender: Archivo > Importar > glTF 2.0, escoger el archivo GLB. Guardar el proyecto como .blend para editar.
- El nodo del gorro navideño es independiente. Conservar los nombres de clips `idle`, `wave`, `walk`, `thinking`, `replying`, `sleep`, `success`, `wink`, `surprise`, `curious` y el nodo `Gorro navideño` al reexportar.
- No se ha validado el modelo en Blender en este equipo.

## Three.js
Desde la raíz del proyecto, en un entorno con acceso a npm, ejecutar:
```powershell
powershell -ExecutionPolicy RemoteSigned -File scripts/numi/install-three.ps1
```
El script prepara archivos estáticos de Three.js 0.170.0 con licencia. Reiniciar/recompilar el sistema. La integración detecta los archivos locales y usa GLTFLoader para cargar el modelo. No necesita CDN en ejecución. Si no están instalados, se usa la mascota procedural WebGL; no utiliza el GLB ni es visualmente idéntica al modelo de Three.js.

## Uso
La mascota se arrastra y abre el asistente existente. En el engranaje junto a la mascota están las opciones de mostrar/ocultar y permitir paseos (deshabilitados inicialmente). Los paseos se limitan a desplazamientos cortos en escritorio, no se ejecutan con diálogos abiertos o reducción de movimiento. Las preferencias son locales del navegador. La animación no consume tokens ni accede a información clínica.

En la configuración independiente: pequeño, mediano y grande, con preferencia persistente. Expresión habitual permite elegir Automática o cualquiera de los diez clips, previsualizarlo y mantenerlo en la mascota; el estado de una consulta tiene prioridad temporal.