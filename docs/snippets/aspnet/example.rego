package example

# METADATA
# entrypoint: true
allow if {
    input.method == "GET"
    startswith(input.path, "/hello")
}

# METADATA
# entrypoint: true
is_admin if {
    some claim in input.claims
    claim.type == "role"
    claim.value == "admin"
}

# METADATA
# entrypoint: true
check_resource if {
    input.resource == "allowed"
}
