package example

# METADATA
# entrypoint: true
is_admin if data.users[input.user].role == "admin"
