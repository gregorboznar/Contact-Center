function normalizePhoneNumber(input: string) {
  return input.trim().replace(/[\s-]+/g, "")
}

function isInternalExtension(value: string) {
  return /^[0-9]{3,4}$/.test(value)
}

function isSlovenianMobile(value: string) {
  return /^0[0-9]{8}$/.test(value)
}

function toAsteriskDialString(value: string, dialPrefix = "9") {
  if (isInternalExtension(value)) {
    return value
  }

  if (isSlovenianMobile(value)) {
    return `${dialPrefix}${value}`
  }

  return null
}

function buildSipUri(extension: string, templateUri?: string) {
  const fallback = "sip:2001@contact-center.glab.si"
  const source = templateUri?.trim() || fallback
  const atIndex = source.lastIndexOf("@")

  if (atIndex <= 0) {
    return `sip:${extension}@contact-center.glab.si`
  }

  const host = source.slice(atIndex + 1)
  return `sip:${extension}@${host}`
}

export {
  buildSipUri,
  isInternalExtension,
  isSlovenianMobile,
  normalizePhoneNumber,
  toAsteriskDialString,
}
