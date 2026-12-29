package example

# METADATA
# entrypoint: true
allow if {
    print("user:", input.user, "roles:", input.roles)
    "admin" in input.roles
}
