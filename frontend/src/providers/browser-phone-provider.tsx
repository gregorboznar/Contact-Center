import {
  createContext,
  useContext,
  useEffect,
  useRef,
  useState,
  type PropsWithChildren,
} from "react"
import { PhoneCallIcon, PhoneOffIcon } from "lucide-react"
import * as JsSIP from "jssip"
import type {
  ConnectedEvent,
  ConnectingEvent,
  DisconnectEvent,
  RegisteredEvent,
  RTCSessionEvent,
  UnRegisteredEvent,
} from "jssip/lib/UA"
import type {
  EndEvent,
  OutgoingEvent,
  PeerConnectionEvent,
  RTCSession,
} from "jssip/lib/RTCSession"

import { api, getApiErrorMessage } from "@/api"
import { Button } from "@/components/ui/button"
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card"
import {
  isInternalExtension,
  normalizePhoneNumber,
  toAsteriskDialString,
} from "@/lib/phone-number"
import type { CallRecord } from "@/types/calls"
import { useAuth } from "@/providers/auth-provider"

const AUTO_CONNECT_KEY = "browserPhoneAutoConnect"

type RegistrationStatus =
  | "Disconnected"
  | "Connecting"
  | "Reconnecting"
  | "Registered"
  | "Failed"

type BrowserCallStatus =
  | "Idle"
  | "Incoming"
  | "Calling"
  | "Ringing"
  | "InCall"
  | "Ended"
  | "Failed"

type BrowserPhoneContextValue = {
  callHistoryRevision: number
  callStatus: BrowserCallStatus
  connect: () => void
  disconnect: () => void
  error: string
  hasUa: boolean
  hangup: () => void
  isCallActive: boolean
  isMuted: boolean
  isStarting: boolean
  loggingWarning: string
  registrationStatus: RegistrationStatus
  startCall: (input: string) => Promise<void>
  toggleMute: () => void
}

const BrowserPhoneContext = createContext<BrowserPhoneContextValue | null>(null)

function BrowserPhoneProvider({ children }: PropsWithChildren) {
  const { isAuthenticated, isBootstrapping } = useAuth()
  const [registrationStatus, setRegistrationStatus] =
    useState<RegistrationStatus>("Disconnected")
  const [callStatus, setCallStatus] = useState<BrowserCallStatus>("Idle")
  const [incomingCaller, setIncomingCaller] = useState<string | null>(null)
  const [hasUa, setHasUa] = useState(false)
  const [isAnsweringIncoming, setIsAnsweringIncoming] = useState(false)
  const [isMuted, setIsMuted] = useState(false)
  const [isStarting, setIsStarting] = useState(false)
  const [error, setError] = useState("")
  const [loggingWarning, setLoggingWarning] = useState("")
  const [ringtoneBlocked, setRingtoneBlocked] = useState(false)
  const [callHistoryRevision, setCallHistoryRevision] = useState(0)

  const audioRef = useRef<HTMLAudioElement | null>(null)
  const answeringIncomingRef = useRef(false)
  const incomingNotificationRef = useRef<Notification | null>(null)
  const incomingSessionRef = useRef<RTCSession | null>(null)
  const localStreamRef = useRef<MediaStream | null>(null)
  const remoteStreamRef = useRef<MediaStream | null>(null)
  const ringtoneRef = useRef<HTMLAudioElement | null>(null)
  const sessionRef = useRef<RTCSession | null>(null)
  const statusSyncRef = useRef<Promise<void>>(Promise.resolve())
  const uaRef = useRef<JsSIP.UA | null>(null)
  const declinedSessionsRef = useRef(new WeakSet<RTCSession>())
  const disconnectingRef = useRef(false)
  const userHangupRef = useRef(false)
  const registrationStatusRef = useRef<RegistrationStatus>("Disconnected")
  const isAuthenticatedRef = useRef(isAuthenticated)

  const isCallActive =
    isStarting || ["Incoming", "Calling", "Ringing", "InCall"].includes(callStatus)

  function setPhoneRegistrationStatus(status: RegistrationStatus) {
    registrationStatusRef.current = status
    setRegistrationStatus(status)
  }

  function shouldAutoConnect() {
    return localStorage.getItem(AUTO_CONNECT_KEY) === "true"
  }

  function stopRingtone() {
    const ringtone = ringtoneRef.current

    if (!ringtone) {
      return
    }

    ringtone.pause()
    ringtone.currentTime = 0
  }

  async function startRingtone() {
    const ringtone = ringtoneRef.current

    if (!ringtone) {
      return
    }

    try {
      await ringtone.play()
      setRingtoneBlocked(false)
      console.info("[BrowserPhone] ringtone started")
    } catch (playError) {
      setRingtoneBlocked(true)
      console.warn("[BrowserPhone] ringtone blocked by browser", playError)
    }
  }

  async function enableRingtoneSound() {
    const ringtone = ringtoneRef.current

    if (!ringtone) {
      return
    }

    try {
      await ringtone.play()
      setRingtoneBlocked(false)
      console.info("[BrowserPhone] ringtone started")
    } catch (playError) {
      setRingtoneBlocked(true)
      console.warn("[BrowserPhone] ringtone blocked by browser", playError)
    }
  }

  async function unlockRingtone() {
    const ringtone = ringtoneRef.current

    if (!ringtone) {
      return
    }

    const previousVolume = ringtone.volume

    try {
      ringtone.volume = 0
      await ringtone.play()
      ringtone.pause()
      ringtone.currentTime = 0
      ringtone.volume = previousVolume
      setRingtoneBlocked(false)
    } catch {
      ringtone.volume = previousVolume
    }
  }

  function stopLocalMedia() {
    localStreamRef.current?.getTracks().forEach((track) => track.stop())
    localStreamRef.current = null
  }

  function clearRemoteAudio() {
    remoteStreamRef.current = null

    if (audioRef.current) {
      audioRef.current.pause()
      audioRef.current.srcObject = null
    }
  }

  function closeIncomingNotification() {
    incomingNotificationRef.current?.close()
    incomingNotificationRef.current = null
  }

  function finishSession(session: RTCSession) {
    const isActiveSession = sessionRef.current === session
    const isIncomingSession = incomingSessionRef.current === session

    if (!isActiveSession && !isIncomingSession) {
      return
    }

    if (isActiveSession) {
      sessionRef.current = null
    }

    if (isIncomingSession) {
      incomingSessionRef.current = null
      setIncomingCaller(null)
      closeIncomingNotification()
      stopRingtone()
      setRingtoneBlocked(false)
    }

    setIsMuted(false)
    stopLocalMedia()
    clearRemoteAudio()
  }

  function attachRemoteAudio(peerconnection: RTCPeerConnection) {
    peerconnection.addEventListener("track", (event) => {
      const remoteStream = event.streams[0] ?? new MediaStream([event.track])
      remoteStreamRef.current = remoteStream

      if (audioRef.current) {
        audioRef.current.srcObject = remoteStream
        void audioRef.current.play().catch(() => {
          setError("Remote audio was blocked by the browser.")
        })
      }
    })
  }

  function syncCallStatus(
    callId: string,
    status: Exclude<BrowserCallStatus, "Idle" | "Incoming" | "Calling">,
    errorMessage?: string,
  ) {
    statusSyncRef.current = statusSyncRef.current.then(async () => {
      try {
        await api.post(`/calls/${callId}/status`, { status, errorMessage })
        setLoggingWarning("")
        setCallHistoryRevision((revision) => revision + 1)
      } catch (requestError) {
        setLoggingWarning(
          getApiErrorMessage(
            requestError,
            "The call continued, but its latest status could not be saved.",
          ),
        )
      }
    })
  }

  function showNativeIncomingNotification(caller: string) {
    if (!("Notification" in window) || Notification.permission !== "granted") {
      return
    }

    closeIncomingNotification()
    incomingNotificationRef.current = new Notification(
      `Incoming call from ${caller}`,
    )
  }

  function handleIncomingSession(session: RTCSession) {
    if (sessionRef.current || incomingSessionRef.current) {
      session.terminate({ status_code: 486, reason_phrase: "Busy Here" })
      return
    }

    const caller = session.remote_identity?.uri?.user || "Unknown caller"
    console.info("[BrowserPhone] incoming call received", { caller, session })

    incomingSessionRef.current = session
    setIncomingCaller(caller)
    setCallStatus("Incoming")
    setError("")
    showNativeIncomingNotification(caller)
    void startRingtone()

    session.on("peerconnection", ({ peerconnection }: PeerConnectionEvent) => {
      attachRemoteAudio(peerconnection)
    })
    session.on("accepted", () => {
      console.info("[BrowserPhone] incoming call accepted")
    })
    session.on("ended", () => {
      console.info("[BrowserPhone] incoming call ended")
      setCallStatus(disconnectingRef.current ? "Idle" : "Ended")
      finishSession(session)
    })
    session.on("failed", ({ cause }: EndEvent) => {
      console.error("[BrowserPhone] incoming call failed", { cause })
      const wasDeclined = declinedSessionsRef.current.has(session)
      setCallStatus(wasDeclined || disconnectingRef.current ? "Idle" : "Failed")
      finishSession(session)
    })
  }

  function startUa() {
    if (
      uaRef.current ||
      registrationStatusRef.current === "Connecting" ||
      registrationStatusRef.current === "Reconnecting" ||
      registrationStatusRef.current === "Registered"
    ) {
      return
    }

    const password = import.meta.env.VITE_SIP_PASSWORD?.trim()

    if (!password) {
      setPhoneRegistrationStatus("Failed")
      setError("VITE_SIP_PASSWORD is missing.")
      return
    }

    disconnectingRef.current = false
    setPhoneRegistrationStatus("Connecting")
    setError("")
    JsSIP.debug.enable("JsSIP:*")

    try {
      const socket = new JsSIP.WebSocketInterface(
        "wss://contact-center.glab.si:8089/ws",
      )

      const ua = new JsSIP.UA({
        sockets: [socket],
        uri: "sip:2001@contact-center.glab.si",
        authorization_user: "2001",
        password: import.meta.env.VITE_SIP_PASSWORD,
        register: true,
        register_expires: 300,
        session_timers: false,
        display_name: "Contact Center Agent",
      })

      uaRef.current = ua
      setHasUa(true)

      ua.on("connecting", (event: ConnectingEvent) => {
        console.info("[BrowserPhone] connecting", event)
        setPhoneRegistrationStatus(
          shouldAutoConnect() && registrationStatusRef.current === "Reconnecting"
            ? "Reconnecting"
            : "Connecting",
        )
        setError("")
      })
      ua.on("connected", (event: ConnectedEvent) => {
        console.info("[BrowserPhone] connected", event)
      })
      ua.on("disconnected", (event: DisconnectEvent) => {
        console.info("[BrowserPhone] disconnected", event)
        setPhoneRegistrationStatus(
          shouldAutoConnect() && isAuthenticatedRef.current
            ? "Reconnecting"
            : "Disconnected",
        )
      })
      ua.on("registered", (event: RegisteredEvent) => {
        console.info("[BrowserPhone] registered", event)
        setPhoneRegistrationStatus("Registered")
        setError("")
      })
      ua.on("unregistered", (event: UnRegisteredEvent) => {
        console.info("[BrowserPhone] unregistered", event)
        setPhoneRegistrationStatus(
          shouldAutoConnect() && isAuthenticatedRef.current
            ? "Reconnecting"
            : "Disconnected",
        )
      })
      ua.on("registrationFailed", (event: UnRegisteredEvent) => {
        console.error("[BrowserPhone] registrationFailed", {
          cause: event.cause,
          reasonPhrase: event.response?.reason_phrase,
          statusCode: event.response?.status_code,
        })
        setPhoneRegistrationStatus("Failed")
        setError(
          event.cause
            ? `SIP registration failed: ${event.cause}.`
            : "SIP registration failed.",
        )
      })
      ua.on("newRTCSession", (event: RTCSessionEvent) => {
        if (String(event.originator) === "remote") {
          handleIncomingSession(event.session)
        }
      })

      ua.start()
    } catch (setupError) {
      uaRef.current = null
      setHasUa(false)
      setPhoneRegistrationStatus("Failed")
      setError(
        setupError instanceof Error
          ? setupError.message
          : "Could not initialize the browser phone.",
      )
    }
  }

  function connect() {
    localStorage.setItem(AUTO_CONNECT_KEY, "true")
    void unlockRingtone()
    startUa()
  }

  function stopUa(removeAutoConnect: boolean) {
    if (removeAutoConnect) {
      localStorage.removeItem(AUTO_CONNECT_KEY)
    }

    const ua = uaRef.current

    if (!ua) {
      setHasUa(false)
      setPhoneRegistrationStatus("Disconnected")
      return
    }

    disconnectingRef.current = true
    const incomingSession = incomingSessionRef.current

    if (incomingSession) {
      declinedSessionsRef.current.add(incomingSession)
      incomingSession.terminate()
      finishSession(incomingSession)
    }

    const activeSession = sessionRef.current

    if (activeSession) {
      userHangupRef.current = true
      activeSession.terminate()
      finishSession(activeSession)
    }

    ua.stop()
    uaRef.current = null
    setHasUa(false)
    setPhoneRegistrationStatus("Disconnected")
    setCallStatus("Idle")
    setError("")
  }

  function disconnect() {
    stopUa(true)
  }

  async function answerIncomingCall() {
    const session = incomingSessionRef.current

    if (!session || answeringIncomingRef.current) {
      return
    }

    answeringIncomingRef.current = true
    setIsAnsweringIncoming(true)
    console.info("[BrowserPhone] answer clicked")
    stopRingtone()
    setError("")

    try {
      if (!navigator.mediaDevices?.getUserMedia) {
        throw new Error("This browser does not support microphone access.")
      }

      const localStream = await navigator.mediaDevices.getUserMedia({ audio: true })

      if (incomingSessionRef.current !== session) {
        localStream.getTracks().forEach((track) => track.stop())
        return
      }

      localStreamRef.current = localStream

      session.answer({
        mediaConstraints: { audio: true, video: false },
        mediaStream: localStream,
        pcConfig: { iceServers: [] },
      })

      sessionRef.current = session
      incomingSessionRef.current = null
      setIncomingCaller(null)
      closeIncomingNotification()
      setCallStatus("InCall")
    } catch (answerError) {
      stopLocalMedia()
      setError(
        answerError instanceof Error
          ? `Could not answer the call: ${answerError.message}`
          : "Could not answer the call.",
      )
    } finally {
      answeringIncomingRef.current = false
      setIsAnsweringIncoming(false)
    }
  }

  function declineIncomingCall() {
    const session = incomingSessionRef.current

    if (!session) {
      return
    }

    console.info("[BrowserPhone] decline clicked")
    stopRingtone()
    declinedSessionsRef.current.add(session)
    session.terminate()
    finishSession(session)
    setCallStatus("Idle")
  }

  async function startCall(input: string) {
    const ua = uaRef.current

    if (!ua || registrationStatus !== "Registered") {
      setError("The browser phone must be registered before placing a call.")
      return
    }

    const normalizedPhoneNumber = normalizePhoneNumber(input)
    const internalCall = isInternalExtension(normalizedPhoneNumber)
    const asteriskDialString = toAsteriskDialString(normalizedPhoneNumber)

    if (!asteriskDialString) {
      setError(
        "Enter a 3–4 digit internal extension or a nine-digit Slovenian mobile number beginning with 0.",
      )
      return
    }

    setIsStarting(true)
    setError("")
    setLoggingWarning("")
    setCallStatus("Idle")
    userHangupRef.current = false

    let localStream: MediaStream

    try {
      if (!navigator.mediaDevices?.getUserMedia) {
        throw new Error("This browser does not support microphone access.")
      }

      localStream = await navigator.mediaDevices.getUserMedia({
        audio: true,
        video: false,
      })
      localStreamRef.current = localStream
    } catch (mediaError) {
      setCallStatus("Failed")
      setError(
        mediaError instanceof Error
          ? `Microphone access failed: ${mediaError.message}`
          : "Microphone access failed.",
      )
      setIsStarting(false)
      return
    }

    let callLog: CallRecord | null = null

    if (internalCall) {
      setCallStatus("Calling")
    } else {
      try {
        const response = await api.post<CallRecord>("/calls/start-log", {
          phoneNumber: normalizedPhoneNumber,
        })
        callLog = response.data
        setCallStatus("Calling")
        setCallHistoryRevision((revision) => revision + 1)
      } catch (requestError) {
        stopLocalMedia()
        setCallStatus("Failed")
        setError(
          getApiErrorMessage(requestError, "The call log could not be created."),
        )
        setIsStarting(false)
        return
      }
    }

    const handleTerminalEvent = (
      session: RTCSession,
      status: "Ended" | "Failed",
      errorMessage?: string,
    ) => {
      setCallStatus(status)

      if (callLog) {
        syncCallStatus(callLog.id, status, errorMessage)
      }

      finishSession(session)
    }

    try {
      let outgoingSession: RTCSession | null = null
      const session = ua.call(
        `sip:${asteriskDialString}@contact-center.glab.si`,
        {
          mediaConstraints: { audio: true, video: false },
          mediaStream: localStream,
          eventHandlers: {
            peerconnection: ({ peerconnection }) => {
              attachRemoteAudio(peerconnection)
            },
            progress: (event: OutgoingEvent) => {
              if (
                "response" in event &&
                [180, 183].includes(event.response.status_code ?? 0)
              ) {
                setCallStatus("Ringing")

                if (callLog) {
                  syncCallStatus(callLog.id, "Ringing")
                }
              }
            },
            confirmed: () => {
              setCallStatus("InCall")

              if (callLog) {
                syncCallStatus(callLog.id, "InCall")
              }
            },
            ended: () => {
              if (outgoingSession) {
                handleTerminalEvent(outgoingSession, "Ended")
              }
            },
            failed: ({ cause }) => {
              if (outgoingSession) {
                handleTerminalEvent(
                  outgoingSession,
                  userHangupRef.current ? "Ended" : "Failed",
                  userHangupRef.current ? undefined : cause,
                )
              }
            },
          },
        },
      )

      outgoingSession = session
      sessionRef.current = session
      setIsStarting(false)
    } catch (callError) {
      const message =
        callError instanceof Error
          ? callError.message
          : "The SIP call could not be placed."
      setError(message)
      setCallStatus("Failed")

      if (callLog) {
        syncCallStatus(callLog.id, "Failed", message)
      }

      stopLocalMedia()
      setIsStarting(false)
    }
  }

  function hangup() {
    const session = sessionRef.current

    if (!session) {
      return
    }

    userHangupRef.current = true
    session.terminate()
  }

  function toggleMute() {
    const session = sessionRef.current

    if (!session || callStatus !== "InCall") {
      return
    }

    if (isMuted) {
      session.unmute({ audio: true })
      setIsMuted(false)
    } else {
      session.mute({ audio: true })
      setIsMuted(true)
    }
  }

  useEffect(() => {
    const ringtone = new Audio("/sounds/ringtone.mp3")
    ringtone.loop = true
    ringtone.preload = "auto"
    ringtoneRef.current = ringtone

    return () => {
      ringtone.pause()

      if (ringtoneRef.current === ringtone) {
        ringtoneRef.current = null
      }
    }
  }, [])

  useEffect(() => {
    isAuthenticatedRef.current = isAuthenticated
  }, [isAuthenticated])

  useEffect(() => {
    if (isBootstrapping) {
      return
    }

    queueMicrotask(() => {
      if (isAuthenticated) {
        if (shouldAutoConnect()) {
          startUa()
        }

        return
      }

      if (uaRef.current) {
        stopUa(false)
      }
    })
    // startUa and stopUa intentionally use refs and are not cleanup functions.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [isAuthenticated, isBootstrapping])

  useEffect(() => {
    function reconnectWhenVisible() {
      if (
        document.visibilityState !== "visible" ||
        !isAuthenticatedRef.current ||
        !shouldAutoConnect()
      ) {
        return
      }

      const ua = uaRef.current

      if (!ua) {
        startUa()
        return
      }

      if (
        !ua.isConnected() &&
        registrationStatusRef.current !== "Connecting" &&
        registrationStatusRef.current !== "Registered"
      ) {
        setPhoneRegistrationStatus("Reconnecting")

        try {
          ua.start()
        } catch (reconnectError) {
          console.error("[BrowserPhone] reconnect failed", reconnectError)
          setPhoneRegistrationStatus("Failed")
        }
      }
    }

    document.addEventListener("visibilitychange", reconnectWhenVisible)

    return () => {
      document.removeEventListener("visibilitychange", reconnectWhenVisible)
    }
    // The listener reads current state from refs to avoid replacing the UA.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [])

  useEffect(() => {
    if (!["Incoming", "Calling", "Ringing", "InCall"].includes(callStatus)) {
      return
    }

    function warnBeforeLeaving(event: BeforeUnloadEvent) {
      const warning = "You have an active call. Reloading will end the call."
      event.preventDefault()
      event.returnValue = warning
      return warning
    }

    window.addEventListener("beforeunload", warnBeforeLeaving)

    return () => {
      window.removeEventListener("beforeunload", warnBeforeLeaving)
    }
  }, [callStatus])

  return (
    <BrowserPhoneContext.Provider
      value={{
        callHistoryRevision,
        callStatus,
        connect,
        disconnect,
        error,
        hasUa,
        hangup,
        isCallActive,
        isMuted,
        isStarting,
        loggingWarning,
        registrationStatus,
        startCall,
        toggleMute,
      }}
    >
      {children}

      {incomingCaller ? (
        <Card className="fixed right-4 top-4 z-[100] w-[calc(100%-2rem)] max-w-xs border-primary/30 shadow-xl">
          <CardHeader className="gap-0 p-3 pb-2">
            <div className="flex items-center gap-2.5">
              <span className="relative flex size-8 items-center justify-center rounded-full bg-primary/10 text-primary">
                <span className="absolute inset-0 animate-ping rounded-full bg-primary/20" />
                <PhoneCallIcon className="relative size-4" />
              </span>
              <div>
                <CardTitle className="text-sm">Incoming call</CardTitle>
                <p className="mt-0.5 text-xs text-muted-foreground">
                  From: {incomingCaller}
                </p>
              </div>
            </div>
          </CardHeader>
          <CardContent className="grid grid-cols-2 gap-1.5 p-3 pt-0">
            {ringtoneBlocked ? (
              <Button
                type="button"
                variant="ghost"
                size="sm"
                className="col-span-2"
                onClick={() => void enableRingtoneSound()}
              >
                Enable sound
              </Button>
            ) : null}
            <Button
              type="button"
              size="sm"
              className="bg-emerald-600 text-white hover:bg-emerald-700"
              onClick={() => void answerIncomingCall()}
              disabled={isAnsweringIncoming}
            >
              <PhoneCallIcon data-icon="inline-start" />
              {isAnsweringIncoming ? "Answering..." : "Answer"}
            </Button>
            <Button
              type="button"
              size="sm"
              variant="destructive"
              className="bg-red-600 text-white hover:bg-red-700"
              onClick={declineIncomingCall}
            >
              <PhoneOffIcon data-icon="inline-start" />
              Decline
            </Button>
          </CardContent>
        </Card>
      ) : null}

      <audio ref={audioRef} autoPlay className="hidden" />
    </BrowserPhoneContext.Provider>
  )
}

function useBrowserPhone() {
  const context = useContext(BrowserPhoneContext)

  if (!context) {
    throw new Error("useBrowserPhone must be used inside BrowserPhoneProvider")
  }

  return context
}

export { BrowserPhoneProvider, useBrowserPhone }
