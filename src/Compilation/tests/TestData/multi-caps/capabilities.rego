package capabilities

f if {
  s := custom.zeroArgBuiltin()
  is_string(s)
}

f2 if {
  s := custom.otherZeroArgBuiltin()
  is_string(s)
}