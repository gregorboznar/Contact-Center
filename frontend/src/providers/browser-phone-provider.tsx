import {
  createContext,
  useContext,
  useEffect,
  useRef,
  useState,
  type PropsWithChildren,
} from "react"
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
  HoldEvent,
  OutgoingEvent,
  PeerConnectionEvent,
  RTCSession,
} from "jssip/lib/RTCSession"

import { api, getApiErrorMessage } from "@/api"
import {
  ActiveCallBar,
  CallWrapUpDialog,
  IncomingCallPopup,
  type ActiveCallView,
  type WrapUpCallView,
} from "@/components/calls/global-call-workspace"
import {
  isInternalExtension,
  normalizePhoneNumber,
  toAsteriskDialString,
} from "@/lib/phone-number"
import { useAuth } from "@/providers/auth-provider"
import type { CallDirection, CallRecord, CallStatus } from "@/types/calls"

const AUTO_CONNECT_KEY = "browserPhoneAutoConnect"

type RegistrationStatus =
  | "Disconnected"
  | "Connecting"
  | "Reconnecting"
  | "Registered"
  | "Failed"

type BrowserCallStatus = "Idle" | CallStatus

type IncomingCallView = {
  callerName: string | null
  callerNumber: string
}

type SessionMetadata = {
  callId: string | null
  contactName: string | null
  connectedAt: number | null
  direction: CallDirection
  internal: boolean
  logPromise: Promise<CallRecord | null> | null
  phoneNumber: string
  statusSyncPromise: Promise<void>
  terminalHandled: boolean
  wasConnected: boolean
}

type BrowserPhoneContextValue = {
  callHistoryRevision: number
  callStatus: BrowserCallStatus
  connect: () => void
  disconnect: () => void
  error: string
  hasPersistentCallBar: boolean
  hasUa: boolean
  isCallActive: boolean
  isStarting: boolean
  loggingWarning: string
  registrationStatus: RegistrationStatus
  startCall: (input: string) => Promise<void>
}

const BrowserPhoneContext = createContext<BrowserPhoneContextValue | null>(null)

function BrowserPhoneProvider({ children }: PropsWithChildren) {
  const { isAuthenticated, isBootstrapping } = useAuth()
  const [registrationStatus, setRegistrationStatus] =
    useState<RegistrationStatus>("Disconnected")
  const [callStatus, setCallStatus] = useState<BrowserCallStatus>("Idle")
  const [activeCall, setActiveCallState] = useState<ActiveCallView | null>(null)
  const [incomingCall, setIncomingCall] = useState<IncomingCallView | null>(null)
  const [wrapUpCall, setWrapUpCall] = useState<WrapUpCallView | null>(null)
  const [hasUa, setHasUa] = useState(false)
  const [isAnsweringIncoming, setIsAnsweringIncoming] = useState(false)
  const [isMuted, setIsMuted] = useState(false)
  const [isHoldPending, setIsHoldPending] = useState(false)
  const [isStarting, setIsStarting] = useState(false)
  const [isSavingWrapUp, setIsSavingWrapUp] = useState(false)
  const [error, setError] = useState("")
  const [loggingWarning, setLoggingWarning] = useState("")
  const [wrapUpError, setWrapUpError] = useState("")
  const [ringtoneBlocked, setRingtoneBlocked] = useState(false)
  const [callHistoryRevision, setCallHistoryRevision] = useState(0)

  const activeCallRef = useRef<ActiveCallView | null>(null)
  const audioRef = useRef<HTMLAudioElement | null>(null)
  const answeringIncomingRef = useRef(false)
  const declinedSessionsRef = useRef(new WeakSet<RTCSession>())
  const disconnectingRef = useRef(false)
  const incomingNotificationRef = useRef<Notification | null>(null)
  const incomingSessionRef = useRef<RTCSession | null>(null)
  const isAuthenticatedRef = useRef(isAuthenticated)
  const localStreamRef = useRef<MediaStream | null>(null)
  const remoteStreamRef = useRef<MediaStream | null>(null)
  const registrationStatusRef = useRef<RegistrationStatus>("Disconnected")
  const ringtoneRef = useRef<HTMLAudioElement | null>(null)
  const sessionMetadataRef = useRef(new WeakMap<RTCSession, SessionMetadata>())
  const sessionRef = useRef<RTCSession | null>(null)
  const uaRef = useRef<JsSIP.UA | null>(null)
  const userHangupRef = useRef(false)
  const wrapUpStatusSyncRef = useRef<Promise<void>>(Promise.resolve())

  const isCallActive =
    isStarting ||
    incomingCall !== null ||
    (activeCall !== null &&
      ["Calling", "Ringing", "Connected", "OnHold"].includes(activeCall.status))
  const hasPersistentCallBar =
    activeCall?.status === "Connected" || activeCall?.status === "OnHold"

  function setActiveCall(call: ActiveCallView | null) {
    activeCallRef.current = call
    setActiveCallState(call)
  }

  function updateActiveCall(update: Partial<ActiveCallView>) {
    const current = activeCallRef.current

    if (!current) {
      return
    }

    setActiveCall({ ...current, ...update })
  }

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
    try {
      await ringtoneRef.current?.play()
      setRingtoneBlocked(false)
    } catch (playError) {
      console.warn("[BrowserPhone] ringtone remains blocked", playError)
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

  function showNativeIncomingNotification(caller: string) {
    if (!("Notification" in window) || Notification.permission !== "granted") {
      return
    }

    closeIncomingNotification()
    incomingNotificationRef.current = new Notification(`Incoming call from ${caller}`)
  }

  function getMetadata(session: RTCSession) {
    return sessionMetadataRef.current.get(session) ?? null
  }

  function syncSessionStatus(
    session: RTCSession,
    status: CallStatus,
    errorMessage?: string,
  ) {
    const metadata = getMetadata(session)

    if (!metadata || metadata.internal) {
      return
    }

    metadata.statusSyncPromise = metadata.statusSyncPromise.then(async () => {
      const callLog = metadata.callId
        ? null
        : await metadata.logPromise
      const callId = metadata.callId ?? callLog?.id

      if (!callId) {
        return
      }

      metadata.callId = callId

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

  function attachHoldListeners(session: RTCSession) {
    session.on("hold", ({ originator }: HoldEvent) => {
      if (String(originator) !== "local" || sessionRef.current !== session) {
        return
      }

      console.info("[BrowserPhone] call placed on hold")
      setIsHoldPending(false)
      setCallStatus("OnHold")
      updateActiveCall({ status: "OnHold" })
      syncSessionStatus(session, "OnHold")
    })

    session.on("unhold", ({ originator }: HoldEvent) => {
      if (String(originator) !== "local" || sessionRef.current !== session) {
        return
      }

      console.info("[BrowserPhone] call resumed")
      setIsHoldPending(false)
      setCallStatus("Connected")
      updateActiveCall({ status: "Connected" })
      syncSessionStatus(session, "Connected")
    })
  }

  function markSessionConnected(session: RTCSession) {
    const metadata = getMetadata(session)

    if (!metadata || metadata.wasConnected || metadata.terminalHandled) {
      return
    }

    metadata.wasConnected = true
    metadata.connectedAt = Date.now()
    setCallStatus("Connected")
    updateActiveCall({ connectedAt: metadata.connectedAt, status: "Connected" })
    syncSessionStatus(session, "Connected")
    console.info("[BrowserPhone] call connected", {
      direction: metadata.direction,
      phoneNumber: metadata.phoneNumber,
    })
  }

  function cleanUpSession(session: RTCSession) {
    if (sessionRef.current === session) {
      sessionRef.current = null
    }

    if (incomingSessionRef.current === session) {
      incomingSessionRef.current = null
    }

    setIncomingCall(null)
    closeIncomingNotification()
    stopRingtone()
    setRingtoneBlocked(false)
    setIsMuted(false)
    setIsHoldPending(false)
    stopLocalMedia()
    clearRemoteAudio()
    setActiveCall(null)
  }

  async function prepareWrapUp(metadata: SessionMetadata, endedAt: number) {
    const callLog = metadata.callId ? null : await metadata.logPromise
    const callId = metadata.callId ?? callLog?.id

    if (!callId) {
      setLoggingWarning(
        "The connected call ended, but no backend call record is available for wrap-up.",
      )
      return
    }

    metadata.callId = callId
    wrapUpStatusSyncRef.current = metadata.statusSyncPromise
    setWrapUpError("")
    setWrapUpCall({
      callId,
      contactName: metadata.contactName,
      direction: metadata.direction,
      durationSeconds: metadata.connectedAt
        ? Math.max(0, Math.floor((endedAt - metadata.connectedAt) / 1000))
        : 0,
      phoneNumber: metadata.phoneNumber,
    })
  }

  function completeSession(
    session: RTCSession,
    terminalStatus: Extract<CallStatus, "Completed" | "Missed" | "Declined" | "Busy" | "Failed">,
    errorMessage?: string,
  ) {
    const metadata = getMetadata(session)

    if (!metadata || metadata.terminalHandled) {
      return
    }

    metadata.terminalHandled = true
    const endedAt = Date.now()
    setCallStatus(terminalStatus)
    syncSessionStatus(session, terminalStatus, errorMessage)
    cleanUpSession(session)

    if (metadata.wasConnected && !metadata.internal) {
      void prepareWrapUp(metadata, endedAt)
    }
  }

  function beginIncomingLog(metadata: SessionMetadata) {
    metadata.logPromise = api
      .post<CallRecord>("/calls/incoming-log", {
        phoneNumber: metadata.phoneNumber,
      })
      .then(({ data }) => {
        metadata.callId = data.id
        setCallHistoryRevision((revision) => revision + 1)
        return data
      })
      .catch((requestError) => {
        setLoggingWarning(
          getApiErrorMessage(
            requestError,
            "The incoming call continued, but its call log could not be created.",
          ),
        )
        return null
      })
  }

  function handleIncomingSession(session: RTCSession) {
    if (sessionRef.current || incomingSessionRef.current) {
      session.terminate({ status_code: 486, reason_phrase: "Busy Here" })
      return
    }

    const callerNumber = session.remote_identity?.uri?.user || "Unknown caller"
    const callerName = session.remote_identity?.display_name?.trim() || null
    const internalCall = isInternalExtension(normalizePhoneNumber(callerNumber))
    const metadata: SessionMetadata = {
      callId: null,
      contactName: callerName,
      connectedAt: null,
      direction: "Inbound",
      internal: internalCall,
      logPromise: null,
      phoneNumber: callerNumber,
      statusSyncPromise: Promise.resolve(),
      terminalHandled: false,
      wasConnected: false,
    }

    console.info("[BrowserPhone] incoming call", { callerName, callerNumber })
    sessionMetadataRef.current.set(session, metadata)
    incomingSessionRef.current = session
    setIncomingCall({ callerName, callerNumber })
    setCallStatus("Ringing")
    setError("")
    setLoggingWarning("")
    if (!internalCall) {
      beginIncomingLog(metadata)
    }
    showNativeIncomingNotification(callerName || callerNumber)
    void startRingtone()

    session.on("peerconnection", ({ peerconnection }: PeerConnectionEvent) => {
      attachRemoteAudio(peerconnection)
    })
    attachHoldListeners(session)
    session.on("accepted", () => {
      console.info("[BrowserPhone] incoming call accepted")
    })
    session.on("confirmed", () => {
      markSessionConnected(session)
    })
    session.on("ended", () => {
      console.info("[BrowserPhone] incoming call ended")
      completeSession(session, metadata.wasConnected ? "Completed" : "Missed")
    })
    session.on("failed", ({ cause }: EndEvent) => {
      console.error("[BrowserPhone] incoming call failed", { cause })

      if (declinedSessionsRef.current.has(session)) {
        completeSession(session, "Declined")
        return
      }

      completeSession(
        session,
        metadata.wasConnected ? "Failed" : "Missed",
        metadata.wasConnected ? cause : undefined,
      )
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
      completeSession(incomingSession, "Declined")
      incomingSession.terminate()
    }

    const activeSession = sessionRef.current

    if (activeSession) {
      const metadata = getMetadata(activeSession)
      userHangupRef.current = true
      completeSession(
        activeSession,
        metadata?.wasConnected ? "Completed" : "Failed",
      )
      activeSession.terminate()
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

    const metadata = getMetadata(session)

    if (!metadata) {
      return
    }

    answeringIncomingRef.current = true
    setIsAnsweringIncoming(true)
    console.info("[BrowserPhone] answering incoming call")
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
      setIncomingCall(null)
      closeIncomingNotification()
      setActiveCall({
        contactName: metadata.contactName,
        connectedAt: null,
        direction: metadata.direction,
        phoneNumber: metadata.phoneNumber,
        status: "Ringing",
      })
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

    console.info("[BrowserPhone] declining incoming call")
    stopRingtone()
    declinedSessionsRef.current.add(session)
    completeSession(session, "Declined")
    session.terminate()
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

    if (!internalCall) {
      try {
        const response = await api.post<CallRecord>("/calls/start-log", {
          phoneNumber: normalizedPhoneNumber,
        })
        callLog = response.data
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

    setCallStatus("Calling")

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
                updateActiveCall({ status: "Ringing" })

                if (outgoingSession) {
                  syncSessionStatus(outgoingSession, "Ringing")
                }
              }
            },
            confirmed: () => {
              if (outgoingSession) {
                markSessionConnected(outgoingSession)
              }
            },
            ended: () => {
              if (outgoingSession) {
                const metadata = getMetadata(outgoingSession)
                completeSession(
                  outgoingSession,
                  metadata?.wasConnected ? "Completed" : "Failed",
                )
              }
            },
            failed: ({ cause }) => {
              if (!outgoingSession) {
                return
              }

              const metadata = getMetadata(outgoingSession)
              let terminalStatus: "Completed" | "Declined" | "Busy" | "Failed"

              if (metadata?.wasConnected && userHangupRef.current) {
                terminalStatus = "Completed"
              } else if (cause.toLowerCase().includes("busy")) {
                terminalStatus = "Busy"
              } else if (cause.toLowerCase().includes("rejected")) {
                terminalStatus = "Declined"
              } else {
                terminalStatus = "Failed"
              }

              completeSession(
                outgoingSession,
                terminalStatus,
                terminalStatus === "Failed" ? cause : undefined,
              )
            },
          },
        },
      )

      outgoingSession = session
      const metadata: SessionMetadata = {
        callId: callLog?.id ?? null,
        contactName: null,
        connectedAt: null,
        direction: "Outbound",
        internal: internalCall,
        logPromise: callLog ? Promise.resolve(callLog) : null,
        phoneNumber: normalizedPhoneNumber,
        statusSyncPromise: Promise.resolve(),
        terminalHandled: false,
        wasConnected: false,
      }
      sessionMetadataRef.current.set(session, metadata)
      sessionRef.current = session
      attachHoldListeners(session)
      setActiveCall({
        contactName: null,
        connectedAt: null,
        direction: "Outbound",
        phoneNumber: normalizedPhoneNumber,
        status: "Calling",
      })
      setIsStarting(false)
    } catch (callError) {
      const message =
        callError instanceof Error
          ? callError.message
          : "The SIP call could not be placed."
      setError(message)
      setCallStatus("Failed")

      if (callLog) {
        try {
          await api.post(`/calls/${callLog.id}/status`, {
            status: "Failed",
            errorMessage: message,
          })
          setCallHistoryRevision((revision) => revision + 1)
        } catch (requestError) {
          setLoggingWarning(
            getApiErrorMessage(requestError, "The failed call status could not be saved."),
          )
        }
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

    if (!session || !["Connected", "OnHold"].includes(callStatus)) {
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

  function toggleHold() {
    const session = sessionRef.current

    if (!session || isHoldPending || !["Connected", "OnHold"].includes(callStatus)) {
      return
    }

    setIsHoldPending(true)
    setError("")
    const started = callStatus === "OnHold"
      ? session.unhold({}, () => setIsHoldPending(false))
      : session.hold({}, () => setIsHoldPending(false))

    if (!started) {
      setIsHoldPending(false)
      setError(
        callStatus === "OnHold"
          ? "The call could not be resumed."
          : "The call could not be placed on hold.",
      )
    }
  }

  async function saveWrapUp(disposition: string, notes: string) {
    if (!wrapUpCall || isSavingWrapUp) {
      return
    }

    setIsSavingWrapUp(true)
    setWrapUpError("")

    try {
      await wrapUpStatusSyncRef.current
      await api.post(`/calls/${wrapUpCall.callId}/wrap-up`, {
        disposition,
        notes,
      })
      setWrapUpCall(null)
      setCallStatus("Idle")
      setCallHistoryRevision((revision) => revision + 1)
    } catch (requestError) {
      setWrapUpError(
        getApiErrorMessage(
          requestError,
          "The call wrap-up could not be saved. Please try again.",
        ),
      )
    } finally {
      setIsSavingWrapUp(false)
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
    return () => document.removeEventListener("visibilitychange", reconnectWhenVisible)
    // The listener reads current state from refs to avoid replacing the UA.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [])

  useEffect(() => {
    if (callStatus !== "Connected" && callStatus !== "OnHold") {
      return
    }

    function warnBeforeLeaving(event: BeforeUnloadEvent) {
      const warning = "You have an active call. Reloading will end the call."
      event.preventDefault()
      event.returnValue = warning
      return warning
    }

    window.addEventListener("beforeunload", warnBeforeLeaving)
    return () => window.removeEventListener("beforeunload", warnBeforeLeaving)
  }, [callStatus])

  return (
    <BrowserPhoneContext.Provider
      value={{
        callHistoryRevision,
        callStatus,
        connect,
        disconnect,
        error,
        hasPersistentCallBar,
        hasUa,
        isCallActive,
        isStarting,
        loggingWarning,
        registrationStatus,
        startCall,
      }}
    >
      {children}

      {incomingCall ? (
        <IncomingCallPopup
          callerName={incomingCall.callerName}
          callerNumber={incomingCall.callerNumber}
          isAnswering={isAnsweringIncoming}
          onAnswer={() => void answerIncomingCall()}
          onDecline={declineIncomingCall}
          onEnableSound={() => void enableRingtoneSound()}
          ringtoneBlocked={ringtoneBlocked}
        />
      ) : null}

      {activeCall && hasPersistentCallBar ? (
        <ActiveCallBar
          call={activeCall}
          isHoldPending={isHoldPending}
          isMuted={isMuted}
          onEnd={hangup}
          onToggleHold={toggleHold}
          onToggleMute={toggleMute}
        />
      ) : null}

      <CallWrapUpDialog
        key={wrapUpCall?.callId ?? "no-wrap-up"}
        call={wrapUpCall}
        error={wrapUpError}
        isSaving={isSavingWrapUp}
        onSave={saveWrapUp}
      />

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
