package serialization

isArray if {
    r := custom.setOrArray(["1", "2"])
    is_array(r)
}

isSet if {
    r := custom.setOrArray({"1", "2"})
    is_set(r)
}

retSet if {
    r := custom.set()
    is_set(r)
    count(r) == 2
    r == {"1", "2"}
}

retArray if {
    r := custom.array()
    is_array(r)
}

charEncoding if {
    print(input.s)
    input.s == "?a=1&b=x"
}
