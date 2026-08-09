function normalizePhoneNumber(input: string) {
  return input.trim().replace(/[\s-]+/g, "")
}

function isInternalExtension(value: string) {
  return /^[0-9]{3,4}$/.test(value)
}

function isSlovenianMobile(value: string) {
  return /^0[0-9]{8}$/.test(value)
}

function toAsteriskDialString(value: string) {
  if (isInternalExtension(value)) {
    return value
  }

  if (isSlovenianMobile(value)) {
    return `9${value}`
  }

  return null
}

export {
  isInternalExtension,
  isSlovenianMobile,
  normalizePhoneNumber,
  toAsteriskDialString,
}
