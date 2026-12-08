cmake_minimum_required(VERSION 3.20)
if(APPLE AND NOT CMAKE_OSX_DEPLOYMENT_TARGET)
  set(CMAKE_OSX_DEPLOYMENT_TARGET "13.0" CACHE STRING "Minimum macOS version" FORCE)
endif()
project(otiosharp_native LANGUAGES CXX)

set(CMAKE_CXX_STANDARD 17)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_CXX_EXTENSIONS OFF)
set(CMAKE_POSITION_INDEPENDENT_CODE ON)
set(CMAKE_CXX_VISIBILITY_PRESET hidden)
set(CMAKE_VISIBILITY_INLINES_HIDDEN ON)
if(NOT CMAKE_BUILD_TYPE AND NOT CMAKE_CONFIGURATION_TYPES)
  set(CMAKE_BUILD_TYPE Release)
endif()
set(CMAKE_MSVC_RUNTIME_LIBRARY "MultiThreaded")

if(MSVC)
  add_compile_options(/guard:cf)
  add_link_options(/guard:cf /DYNAMICBASE /NXCOMPAT /HIGHENTROPYVA)
  if(CMAKE_SYSTEM_PROCESSOR MATCHES "AMD64|x86_64|x64")
    add_link_options(/CETCOMPAT)
  endif()
else()
  add_compile_options(-fstack-protector-strong -U_FORTIFY_SOURCE -D_FORTIFY_SOURCE=2)
  if(NOT APPLE)
    add_link_options(LINKER:-z,relro LINKER:-z,now LINKER:-z,noexecstack)
  endif()
endif()

set(OTIO_SHARED_LIBS OFF CACHE BOOL "" FORCE)
set(OTIO_PYTHON_INSTALL OFF CACHE BOOL "" FORCE)
set(OTIO_CXX_INSTALL OFF CACHE BOOL "" FORCE)
set(OTIO_DEPENDENCIES_INSTALL OFF CACHE BOOL "" FORCE)
set(OTIO_INSTALL_PYTHON_MODULES OFF CACHE BOOL "" FORCE)
set(OTIO_INSTALL_COMMANDLINE_TOOLS OFF CACHE BOOL "" FORCE)
set(OTIO_AUTOMATIC_SUBMODULES OFF CACHE BOOL "" FORCE)
set(BUILD_TESTING OFF CACHE BOOL "" FORCE)

add_subdirectory(../OpenTimelineIO "${CMAKE_BINARY_DIR}/OpenTimelineIO" EXCLUDE_FROM_ALL)

include(cmake/StreamingSerializer.cmake)
otiosharp_add_streaming_serializer(opentimelineio)

add_library(otiosharp_native SHARED src/otio_c.cpp src/otio_model.cpp)
target_include_directories(otiosharp_native PUBLIC include)
target_compile_definitions(otiosharp_native PRIVATE OTIO_C_BUILDING)
get_filename_component(OTIO_ROOT "${CMAKE_CURRENT_SOURCE_DIR}/../OpenTimelineIO" ABSOLUTE)
target_include_directories(otiosharp_native PRIVATE
  "${CMAKE_CURRENT_SOURCE_DIR}/patches"
  "${OTIO_ROOT}/src"
  "${OTIO_ROOT}/src/deps/Imath/src"
  "${OTIO_ROOT}/src/deps/rapidjson/include"
  "${CMAKE_BINARY_DIR}/OpenTimelineIO/src")
target_link_libraries(otiosharp_native PRIVATE opentimelineio opentime)

if(WIN32)
  target_compile_definitions(otiosharp_native PRIVATE NOMINMAX)
elseif(APPLE)
  target_link_options(otiosharp_native PRIVATE
    "LINKER:-exported_symbols_list,${CMAKE_CURRENT_SOURCE_DIR}/otio_c.exports")
else()
  target_link_options(otiosharp_native PRIVATE
    -static-libstdc++ -static-libgcc
    "LINKER:--version-script=${CMAKE_CURRENT_SOURCE_DIR}/otio_c.map"
    "LINKER:--exclude-libs,ALL")
endif()

set_target_properties(otiosharp_native PROPERTIES OUTPUT_NAME "otiosharp_native")
if(WIN32)
  set_target_properties(otiosharp_native PROPERTIES PREFIX "")
else()
  set_target_properties(otiosharp_native PROPERTIES PREFIX "lib")
endif()
