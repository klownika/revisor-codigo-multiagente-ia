import { useEffect, useState, type FormEvent } from 'react'
import { jsPDF } from 'jspdf'

const API = 'http://localhost:5134/api/revisiones'

interface Hallazgo {
  agente: string
  severidad: string
  linea: number | null
  regla: string
  mensaje: string
  sugerencia: string
}

interface Ejecucion {
  agente: string
  estado: string
  proveedorLlm: string | null
  duracionMs: number
}

interface Decision {
  aprobado: boolean
  revisor: string
  comentario: string | null
  fecha: string
}

interface Revision {
  id: string
  codigo: string
  autor: string
  estado: string
  fechaCreacion: string
  veredicto: string | null
  sintesis: string | null
  error: string | null
  duracionTotalMs: number
  ejecuciones: Ejecucion[]
  hallazgosFinales: Hallazgo[]
  decision: Decision | null
}

const EJEMPLO = `public class PedidoService
{
    public string Obtener(string cliente)
    {
        var apiKey = "demo-secret-123";
        var sql = "SELECT * FROM Pedidos WHERE Cliente = '" + cliente + "'";
        var n = new Random().Next(1, 100);
        try { if (n > 25) return sql; }
        catch (Exception) { }
        return "";
    }
}`

export default function App() {
  const [lista, setLista] = useState<Revision[]>([])
  const [actual, setActual] = useState<Revision | null>(null)
  const [autor, setAutor] = useState('')
  const [codigo, setCodigo] = useState('')
  const [revisor, setRevisor] = useState('')
  const [comentario, setComentario] = useState('')
  const [error, setError] = useState('')
  const [enviando, setEnviando] = useState(false)

  async function cargarLista() {
    try {
      const res = await fetch(API)
      if (res.ok) setLista(await res.json())
    } catch {
      setError('No se pudo conectar con http://localhost:5134')
    }
  }

  useEffect(() => {
    void cargarLista()
  }, [])

  useEffect(() => {
    if (!actual) return
    if (actual.estado !== 'Pendiente' && actual.estado !== 'EnEjecucion') return

    const id = setInterval(async () => {
      const res = await fetch(`${API}/${actual.id}`)
      if (!res.ok) return
      const rev: Revision = await res.json()
      setActual(rev)
      if (rev.estado !== 'Pendiente' && rev.estado !== 'EnEjecucion') void cargarLista()
    }, 1000)

    return () => clearInterval(id)
  }, [actual?.id, actual?.estado])

  async function enviar(e: FormEvent) {
    e.preventDefault()
    setError('')
    setEnviando(true)
    try {
      const res = await fetch(API, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ autor, lenguaje: 'csharp', codigo })
      })
      const data = await res.json()
      if (!res.ok) throw new Error(data.error ?? 'Error al crear revisión')

      setCodigo('')
      const det = await fetch(`${API}/${data.id}`)
      if (det.ok) setActual(await det.json())
      void cargarLista()
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Error de conexión')
    } finally {
      setEnviando(false)
    }
  }

  async function decidir(aprobar: boolean) {
    if (!actual) return
    setError('')
    try {
      const res = await fetch(`${API}/${actual.id}/${aprobar ? 'aprobar' : 'rechazar'}`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ revisor, comentario: comentario || null })
      })
      const data = await res.json()
      if (!res.ok) throw new Error(data.error ?? 'No se pudo guardar la decisión')

      setActual(data)
      setComentario('')
      void cargarLista()
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Error al decidir')
    }
  }

  function exportarPdf(rev: Revision) {
    const doc = new jsPDF({ unit: 'mm', format: 'a4' })
    const ancho = 180
    let y = 18

    const agregarTexto = (texto: string, size = 10, bold = false, color: [number, number, number] = [30, 30, 45]) => {
      doc.setFont('helvetica', bold ? 'bold' : 'normal')
      doc.setFontSize(size)
      doc.setTextColor(color[0], color[1], color[2])
      const lineas = doc.splitTextToSize(texto, ancho) as string[]
      for (const l of lineas) {
        if (y > 278) {
          doc.addPage()
          y = 18
        }
        doc.text(l, 15, y)
        y += size * 0.45 + 1.2
      }
    }

    doc.setFillColor(12, 12, 20)
    doc.rect(0, 0, 210, 26, 'F')
    doc.setDrawColor(124, 92, 255)
    doc.setLineWidth(1)
    doc.line(0, 26, 210, 26)

    doc.setFont('helvetica', 'bold')
    doc.setFontSize(16)
    doc.setTextColor(255, 255, 255)
    doc.text('Informe de Revisión de Código', 15, 13)
    doc.setFont('helvetica', 'normal')
    doc.setFontSize(9.5)
    doc.setTextColor(196, 181, 253)
    doc.text(`ID: ${rev.id}`, 15, 20)

    y = 36
    agregarTexto(`Autor: ${rev.autor}`, 11, true)
    agregarTexto(`Fecha de creación: ${new Date(rev.fechaCreacion).toLocaleString()}`, 10)
    agregarTexto(`Estado: ${rev.estado}${rev.veredicto ? `   |   Veredicto: ${rev.veredicto.toUpperCase()}` : ''}`, 10)
    y += 3

    agregarTexto('Decisión del revisor', 12, true, [91, 61, 214])
    if (rev.decision) {
      agregarTexto(`Resultado: ${rev.decision.aprobado ? 'Aprobada' : 'Rechazada'} por ${rev.decision.revisor}`, 10, true)
      agregarTexto(`Fecha de decisión: ${new Date(rev.decision.fecha).toLocaleString()}`, 10)
      agregarTexto(`Comentario: ${rev.decision.comentario?.trim() || 'Sin comentarios.'}`, 10)
    } else {
      agregarTexto('Pendiente de decisión humana.', 10)
    }
    y += 3

    if (rev.sintesis) {
      agregarTexto('Síntesis general', 12, true, [91, 61, 214])
      agregarTexto(rev.sintesis, 10)
      y += 3
    }

    agregarTexto(`Hallazgos (${rev.hallazgosFinales.length})`, 12, true, [91, 61, 214])
    if (rev.hallazgosFinales.length === 0) {
      agregarTexto('No se encontraron hallazgos.', 10)
    } else {
      rev.hallazgosFinales.forEach((h, i) => {
        const ubicacion = h.linea ? ` · Línea ${h.linea}` : ''
        agregarTexto(`${i + 1}. [${h.severidad}] ${h.regla} (${h.agente}${ubicacion})`, 10.5, true)
        agregarTexto(h.mensaje, 9.5)
        if (h.sugerencia) agregarTexto(`Sugerencia: ${h.sugerencia}`, 9.5, false, [85, 85, 110])
        y += 2
      })
    }

    doc.save(`informe-${rev.autor}-${rev.id.slice(0, 8)}.pdf`)
  }

  return (
    <div className="contenedor">
      <header className="topbar">
        <div className="marca">
          <img src="/logo.jpg" alt="Logo" className="logo" />
          <div>
            <h1>Revisor de Código Multiagente</h1>
            <p className="suave">Análisis C# con subagentes de Seguridad, Calidad y Pruebas</p>
          </div>
        </div>
        <button type="button" className="btn-secundario" onClick={() => void cargarLista()}>
          Actualizar
        </button>
      </header>

      {error && <p className="error">{error}</p>}

      <div className="grid">
        <aside>
          <form className="caja" onSubmit={enviar}>
            <div className="fila-entre">
              <h2>Nueva revisión</h2>
              <button
                type="button"
                className="btn-secundario btn-mini"
                onClick={() => {
                  setAutor((a) => a || 'keily')
                  setCodigo(EJEMPLO)
                }}
              >
                Cargar ejemplo
              </button>
            </div>
            <input
              placeholder="Nombre del autor"
              value={autor}
              onChange={(e) => setAutor(e.target.value)}
            />
            <textarea
              rows={15}
              className="editor-codigo"
              placeholder="Pega aquí tu código C# para analizar..."
              value={codigo}
              onChange={(e) => setCodigo(e.target.value)}
            />
            <button type="submit" disabled={enviando}>
              {enviando ? 'Enviando...' : 'Analizar código'}
            </button>
          </form>

          <div className="caja">
            <h2>Historial ({lista.length})</h2>
            {lista.length === 0 ? (
              <p className="suave">Aún no hay revisiones.</p>
            ) : (
              <ul className="lista">
                {lista.map((r) => (
                  <li key={r.id}>
                    <button
                      type="button"
                      className={actual?.id === r.id ? 'activo' : ''}
                      onClick={() => setActual(r)}
                    >
                      <div className="fila-entre">
                        <strong>{r.autor}</strong>
                        <span className="tag">{r.estado}</span>
                      </div>
                      <small className="suave">
                        {new Date(r.fechaCreacion).toLocaleString()}
                        {r.veredicto ? ` · ${r.veredicto}` : ''}
                      </small>
                    </button>
                  </li>
                ))}
              </ul>
            )}
          </div>
        </aside>

        <main className="caja panel-detalle">
          {!actual ? (
            <div className="vacio">
              <p className="suave">Envía un fragmento de código o selecciona una revisión del historial.</p>
            </div>
          ) : (
            <div className="detalle">
              <div className="fila-entre">
                <div>
                  <h2>{actual.autor}</h2>
                  <small className="suave">{new Date(actual.fechaCreacion).toLocaleString()}</small>
                </div>
                <div className="fila">
                  <span className="tag tag-violeta">{actual.estado}</span>
                  {actual.veredicto && <span className={`tag veredicto-${actual.veredicto}`}>{actual.veredicto}</span>}
                  <button
                    type="button"
                    className="btn-secundario"
                    onClick={() => exportarPdf(actual)}
                  >
                    Exportar informe PDF
                  </button>
                </div>
              </div>

              {actual.error && <p className="error">{actual.error}</p>}

              {actual.sintesis && (
                <div className="subcaja">
                  <h3>Síntesis</h3>
                  <p>{actual.sintesis}</p>
                </div>
              )}

              {actual.ejecuciones.length > 0 && (
                <div>
                  <h3>Agentes</h3>
                  <div className="agentes">
                    {actual.ejecuciones.map((ej) => (
                      <div key={ej.agente} className="subcaja agente-card">
                        <strong>{ej.agente}</strong>
                        <span className="suave">
                          {ej.estado}
                          {ej.proveedorLlm ? ` · ${ej.proveedorLlm} (${ej.duracionMs} ms)` : ''}
                        </span>
                      </div>
                    ))}
                  </div>
                </div>
              )}

              <div>
                <h3>Hallazgos ({actual.hallazgosFinales.length})</h3>
                {actual.hallazgosFinales.length === 0 ? (
                  <p className="suave">Sin hallazgos.</p>
                ) : (
                  <ul className="hallazgos">
                    {actual.hallazgosFinales.map((h, i) => (
                      <li key={i} className="subcaja">
                        <div className="fila">
                          <span className={`sev sev-${h.severidad.toLowerCase()}`}>{h.severidad}</span>
                          <strong>{h.regla}</strong>
                          <span className="suave">
                            {h.agente}{h.linea ? ` · línea ${h.linea}` : ''}
                          </span>
                        </div>
                        <p>{h.mensaje}</p>
                        {h.sugerencia && <small className="suave">Sugerencia: {h.sugerencia}</small>}
                      </li>
                    ))}
                  </ul>
                )}
              </div>

              {actual.estado === 'EsperandoAprobacion' && (
                <div className="subcaja">
                  <h3>Decisión del revisor</h3>
                  <div className="fila">
                    <input
                      placeholder="Revisor (distinto al autor)"
                      value={revisor}
                      onChange={(e) => setRevisor(e.target.value)}
                    />
                    <input
                      placeholder="Comentario (opcional)"
                      value={comentario}
                      onChange={(e) => setComentario(e.target.value)}
                    />
                  </div>
                  <div className="fila">
                    <button type="button" className="ok" onClick={() => void decidir(true)}>
                      Aprobar
                    </button>
                    <button type="button" className="no" onClick={() => void decidir(false)}>
                      Rechazar
                    </button>
                  </div>
                </div>
              )}

              {actual.decision && (
                <div className="subcaja">
                  <h3>Decisión registrada</h3>
                  <p>
                    <strong>{actual.decision.aprobado ? 'Aprobada' : 'Rechazada'}</strong> por{' '}
                    <strong>{actual.decision.revisor}</strong> ({new Date(actual.decision.fecha).toLocaleString()})
                  </p>
                  {actual.decision.comentario && (
                    <p className="suave">Comentario: {actual.decision.comentario}</p>
                  )}
                </div>
              )}
            </div>
          )}
        </main>
      </div>
    </div>
  )
}
