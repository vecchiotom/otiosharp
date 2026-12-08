set(OTIOSHARP_PINNED_SERIALIZATION_SHA256
    "c33985f2f740d1f1a561323692b47a7bccc78630ec15a4fd9765256d0387c3ac")

function(otiosharp_add_streaming_serializer core_target)
  get_filename_component(core_serialization
    "${CMAKE_CURRENT_SOURCE_DIR}/../OpenTimelineIO/src/opentimelineio/serialization.cpp" ABSOLUTE)
  file(READ "${core_serialization}" core_text)
  string(REPLACE "\r\n" "\n" core_text "${core_text}")
  string(SHA256 actual_sha256 "${core_text}")
  if(NOT actual_sha256 STREQUAL OTIOSHARP_PINNED_SERIALIZATION_SHA256)
    message(FATAL_ERROR
      "The OpenTimelineIO serialization.cpp changed (sha256 of its LF-normalized text ${actual_sha256}, pinned "
      "${OTIOSHARP_PINNED_SERIALIZATION_SHA256}). Review native/otio_c/patches/serialization_sink.inc "
      "against it, then update OTIOSHARP_PINNED_SERIALIZATION_SHA256.")
  endif()

  set(patches_dir "${CMAKE_CURRENT_SOURCE_DIR}/patches")
  set(patched_unit "${CMAKE_BINARY_DIR}/patched/serialization.cpp")
  set(patched_content
    "#include \"${core_serialization}\"\n#include \"${patches_dir}/serialization_sink.inc\"\n")
  set(existing_content "")
  if(EXISTS "${patched_unit}")
    file(READ "${patched_unit}" existing_content)
  endif()
  if(NOT existing_content STREQUAL patched_content)
    file(WRITE "${patched_unit}" "${patched_content}")
  endif()

  get_target_property(core_sources ${core_target} SOURCES)
  get_target_property(core_source_dir ${core_target} SOURCE_DIR)
  set(replaced FALSE)
  set(new_sources "")
  foreach(source IN LISTS core_sources)
    get_filename_component(absolute_source "${source}" ABSOLUTE BASE_DIR "${core_source_dir}")
    if(absolute_source STREQUAL core_serialization)
      list(APPEND new_sources "${patched_unit}")
      set(replaced TRUE)
    else()
      list(APPEND new_sources "${source}")
    endif()
  endforeach()
  if(NOT replaced)
    message(FATAL_ERROR "serialization.cpp is not a source of ${core_target}")
  endif()
  set_property(TARGET ${core_target} PROPERTY SOURCES ${new_sources})
  target_include_directories(${core_target} PRIVATE "${patches_dir}")
  set_property(SOURCE "${patched_unit}" PROPERTY OBJECT_DEPENDS
    "${core_serialization}" "${patches_dir}/serialization_sink.inc" "${patches_dir}/serialization_sink.h")
endfunction()
