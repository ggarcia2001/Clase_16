Imports Microsoft.AspNetCore.Http
Imports Microsoft.Data.SqlClient
Imports Microsoft.EntityFrameworkCore
Imports Microsoft.Extensions.Logging
Imports Clase16.Exceptions

Namespace Middleware

    Public Class ManejoErroresMiddleware

        Private Const MensajeErrorInesperado As String = "Ocurrió un problema inesperado. Por favor, intentá nuevamente más tarde."
        Private Const MensajeConflictoDatos As String = "No pudimos guardar los cambios por un conflicto con los datos existentes."
        Private Const MensajeConcurrencia As String = "El registro fue modificado por otro usuario. Recargá los datos e intentá de nuevo."
        Private Const MensajeServicioNoDisponible As String = "El servicio de datos no está disponible en este momento. Intentá nuevamente más tarde."

        Private ReadOnly _next As RequestDelegate
        Private ReadOnly _logger As ILogger(Of ManejoErroresMiddleware)

        Public Sub New(nextDelegate As RequestDelegate, logger As ILogger(Of ManejoErroresMiddleware))
            _next = nextDelegate
            _logger = logger
        End Sub

        Public Async Function InvokeAsync(context As HttpContext) As Task
            Dim codigo As Integer = 0
            Dim mensaje As String = String.Empty
            Dim excepcion As Exception = Nothing
            Dim esperado As Boolean = False

            Try
                Await _next(context)
            Catch ex As NotFoundException
                codigo = StatusCodes.Status404NotFound
                mensaje = ex.Message
                excepcion = ex
                esperado = True
            Catch ex As BadRequestException
                codigo = StatusCodes.Status400BadRequest
                mensaje = ex.Message
                excepcion = ex
                esperado = True
            Catch ex As ConflictException
                codigo = StatusCodes.Status409Conflict
                mensaje = ex.Message
                excepcion = ex
                esperado = True
            Catch ex As BadHttpRequestException
                codigo = StatusCodes.Status400BadRequest
                mensaje = "No pudimos leer los datos enviados. Revisá que el formato sea correcto."
                excepcion = ex
                esperado = True
            Catch ex As DbUpdateConcurrencyException
                codigo = StatusCodes.Status409Conflict
                mensaje = MensajeConcurrencia
                excepcion = ex
            Catch ex As DbUpdateException
                codigo = StatusCodes.Status409Conflict
                mensaje = MensajeConflictoDatos
                excepcion = ex
            Catch ex As SqlException
                codigo = StatusCodes.Status503ServiceUnavailable
                mensaje = MensajeServicioNoDisponible
                excepcion = ex
            Catch ex As Exception
                codigo = StatusCodes.Status500InternalServerError
                mensaje = MensajeErrorInesperado
                excepcion = ex
            End Try

            If excepcion IsNot Nothing Then
                Registrar(context, excepcion, codigo, esperado)
            End If

            If codigo = 0 AndAlso context.Response.StatusCode >= 400 AndAlso Not context.Response.HasStarted AndAlso context.Response.ContentType Is Nothing Then
                codigo = context.Response.StatusCode
                mensaje = ObtenerMensajeEstandar(codigo)
            End If

            If codigo <> 0 Then
                Await ResponderAsync(context, codigo, mensaje)
            End If
        End Function

        Private Sub Registrar(context As HttpContext, excepcion As Exception, codigo As Integer, esperado As Boolean)
            If esperado Then
                _logger.LogWarning("Error {Codigo} en {Metodo} {Ruta}: {Mensaje} (TraceId {TraceId})",
                                   codigo, context.Request.Method, context.Request.Path, excepcion.Message, context.TraceIdentifier)
            Else
                _logger.LogError(excepcion, "Error técnico {Codigo} en {Metodo} {Ruta} (TraceId {TraceId})",
                                 codigo, context.Request.Method, context.Request.Path, context.TraceIdentifier)
            End If
        End Sub

        Private Shared Function ObtenerMensajeEstandar(codigo As Integer) As String
            Select Case codigo
                Case StatusCodes.Status404NotFound
                    Return "No encontramos lo que estás buscando. Revisá la dirección e intentá de nuevo."
                Case StatusCodes.Status405MethodNotAllowed
                    Return "Ese método no está permitido para esta dirección."
                Case StatusCodes.Status415UnsupportedMediaType
                    Return "No podemos leer ese formato de datos. Enviá el contenido como JSON."
                Case Else
                    Return "No pudimos procesar tu solicitud. Revisá los datos e intentá de nuevo."
            End Select
        End Function

        Private Shared Async Function ResponderAsync(context As HttpContext, codigo As Integer, mensaje As String) As Task
            If context.Response.HasStarted Then
                Return
            End If

            context.Response.Clear()
            context.Response.StatusCode = codigo
            context.Response.ContentType = "application/json; charset=utf-8"

            Await context.Response.WriteAsync(New ErrorRespuesta(codigo, mensaje, context.TraceIdentifier).ToJson())
        End Function

    End Class

End Namespace
